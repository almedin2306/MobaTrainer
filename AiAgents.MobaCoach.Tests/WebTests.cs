using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using AiAgents.MobaCoach.Application.Learning;
using AiAgents.MobaCoach.Application.Sessions;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Enums;
using AiAgents.MobaCoach.Infrastructure;
using Xunit;

namespace AiAgents.MobaCoach.Tests;

/// <summary>
/// Runs the real application against a temporary database
/// </summary>
public abstract class WebTestBase : IDisposable
{
    private readonly string _database = Path.Combine(Path.GetTempPath(), $"moba-test-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> _app;
    protected readonly HttpClient _http;

    protected WebTestBase()
    {
        _app = CreateApp();
        _http = _app.CreateClient();
    }

    private WebApplicationFactory<Program> CreateApp() => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        b.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={_database}"));

    public void Dispose()
    {
        _app.Dispose();
        SqliteConnection.ClearAllPools();
        File.Delete(_database);
    }

    protected async Task<JsonElement> Post(string path, object? body = null)
    {
        var response = await _http.PostAsJsonAsync(path, body ?? new { });
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    protected async Task<string> Create(string player, bool watchAi = false) =>
        (await Post("/api/session", new { playerId = player, watchAi })).GetProperty("sessionId").GetString()!;

    protected async Task<JsonElement> Get(string path) => await _http.GetFromJsonAsync<JsonElement>(path);

    protected async Task<HubConnection> Join(string session)
    {
        var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(_http.BaseAddress!, "/gamehub"), o => o.HttpMessageHandlerFactory = _ => _app.Server.CreateHandler())
            .Build();
        await hub.StartAsync();
        await hub.InvokeAsync("JoinSession", Guid.Parse(session));
        return hub;
    }

    protected LiveSession Live(string session) =>
        _app.Services.GetRequiredService<LiveSessionRegistry>().Find(Guid.Parse(session))!;

    protected MobaCoachDbContext OpenDatabase() =>
        new(new DbContextOptionsBuilder<MobaCoachDbContext>().UseSqlite($"Data Source={_database}").Options);
}

// Separate classes run in parallel
public class SessionTests : WebTestBase
{
    [Fact]
    public async Task Two_players_play_at_the_same_time()
    {
        var a = await Create("anna");
        var b = await Create("ben");
        await Post($"/api/session/{a}/start");
        await Post($"/api/session/{b}/start");
        await Task.Delay(1500);

        foreach (var id in new[] { a, b })
            Assert.InRange((await Get($"/api/session/{id}")).GetProperty("gameTimeSeconds").GetDouble(), 0.5, 3);
    }
}

public class PauseTests : WebTestBase
{
    [Fact]
    public async Task Pause_and_stop_are_never_lost()
    {
        for (var i = 0; i < 10; i++)
        {
            var id = await Create("anna");
            await Post($"/api/session/{id}/start");
            await Task.Delay(130);
            Assert.Equal("Paused", (await Post($"/api/session/{id}/pause")).GetProperty("status").GetString());

            var time = (await Get($"/api/session/{id}")).GetProperty("gameTimeSeconds").GetDouble();
            await Task.Delay(150);
            Assert.Equal(time, (await Get($"/api/session/{id}")).GetProperty("gameTimeSeconds").GetDouble());

            await Post($"/api/session/{id}/resume");
            await Post($"/api/session/{id}/stop");
            Assert.Equal("Completed", (await Get($"/api/session/{id}")).GetProperty("status").GetString());
        }
    }
}

public class RequestTests : WebTestBase
{
    [Fact]
    public async Task Invalid_requests_are_refused()
    {
        var id = await Create("anna");
        Assert.Equal(HttpStatusCode.Conflict, (await _http.PostAsync($"/api/session/{id}/pause", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.PostAsync($"/api/session/{Guid.NewGuid()}/start", null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await _http.PostAsJsonAsync("/api/session", new { playerId = new string('x', 101) })).StatusCode);
    }

    [Fact]
    public async Task Browser_receives_the_game_and_the_coach_and_can_move()
    {
        var id = await Create("anna");
        await using var hub = await Join(id);
        var moved = new TaskCompletionSource();
        var coached = new TaskCompletionSource();
        hub.On<JsonElement>("GameState", s =>
        {
            if (s.GetProperty("hero").GetProperty("x").GetInt32() == 2) moved.TrySetResult();
        });
        hub.On<JsonElement>("CoachUpdate", c =>
        {
            if (c.GetProperty("sense").GetProperty("healthPct").GetDouble() > 0) coached.TrySetResult();
        });

        await Post($"/api/session/{id}/start");
        await hub.InvokeAsync("KeyboardMove", "right");
        await Task.WhenAll(moved.Task, coached.Task).WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Coach_forgets_a_player_also_in_a_running_session()
    {
        var id = await Create("anna");
        var learner = Live(id).Coach.Learner;
        await learner.LearnFromExperienceAsync(new AdviceOutcome("LastHitNow", true), default);
        await Post($"/api/session/{id}/start"); // Saves
        Assert.Single((await Get("/api/player/progress?playerId=anna")).GetProperty("learned").EnumerateArray());

        (await _http.DeleteAsync("/api/player/learning?playerId=anna")).EnsureSuccessStatusCode();

        Assert.Empty((await Get("/api/player/progress?playerId=anna")).GetProperty("learned").EnumerateArray());
        Assert.Equal(0.5, learner.GetEffectiveness("LastHitNow"));
    }

    [Fact]
    public async Task Player_goes_on_at_the_level_of_the_last_session()
    {
        async Task<string?> StartLevel(string player, bool watchAi = false) =>
            (await Get($"/api/session/{await Create(player, watchAi)}")).GetProperty("difficultyLevel").GetString();

        foreach (var watchAi in new[] { false, true })
        {
            var id = await Create("anna", watchAi);
            await Post($"/api/session/{id}/start");
            Live(id).Session.DifficultyLevel = DifficultyLevel.Expert;
            await Post($"/api/session/{id}/stop");
        }

        var next = await Create("anna");
        Assert.Equal(DifficultyLevel.Expert, Live(next).Session.DifficultyLevel);
        Assert.Equal(55, Live(next).State.Hero.AttackDamage); // The game itself is at that level too
        Assert.Equal("Beginner", await StartLevel("ben"));
        Assert.Equal("Beginner", await StartLevel("anna", watchAi: true));
    }

    [Fact]
    public async Task Session_without_play_reports_no_percentages()
    {
        var result = await Get($"/api/session/{await Create("anna")}");
        Assert.Equal(JsonValueKind.Null, result.GetProperty("dodgePercentage").ValueKind);
        Assert.Equal(JsonValueKind.Null, result.GetProperty("lastHitPercentage").ValueKind);
    }

    [Fact]
    public async Task Game_pauses_when_the_player_disconnects()
    {
        var id = await Create("anna");
        var hub = await Join(id);
        await Post($"/api/session/{id}/start");
        await hub.DisposeAsync();
        await Task.Delay(500);
        Assert.Equal("Paused", (await Get($"/api/session/{id}")).GetProperty("status").GetString());
    }
}

public class PersistenceTests : WebTestBase
{
    [Fact]
    public async Task Metrics_advice_and_learning_reach_the_database()
    {
        var id = await Create("ignored", watchAi: true);
        await Post($"/api/session/{id}/start");
        await Task.Delay(17_000); // One evaluation (15 s) plus some margin
        await Post($"/api/session/{id}/stop");

        await using var db = OpenDatabase();
        var session = await db.Sessions.Include(s => s.MetricsHistory).Include(s => s.AdviceHistory).SingleAsync();
        Assert.Equal("ai-bot", session.PlayerId);
        Assert.Single(session.MetricsHistory);
        Assert.Equal(session.AdviceGiven, session.AdviceHistory.Count);
        Assert.Contains(session.AdviceHistory, a => a.WasEffective != null);
        Assert.Equal(session.AdviceHistory.Count(a => a.WasEffective != null),
            await db.AdviceEffectiveness.SumAsync(a => a.TimesGiven));
    }

    [Fact]
    public async Task Database_of_the_first_version_is_upgraded_without_losing_data()
    {
        var path = Path.Combine(Path.GetTempPath(), $"moba-old-{Guid.NewGuid():N}.db");
        var options = new DbContextOptionsBuilder<MobaCoachDbContext>().UseSqlite($"Data Source={path}").Options;
        var id = Guid.NewGuid();

        // Recreate the old situation: first schema, no migration history
        await using (var db = new MobaCoachDbContext(options))
        {
            var migrator = db.GetInfrastructureMigrator();
            await migrator.MigrateAsync(db.Database.GetMigrations().First());
            await db.Database.ExecuteSqlRawAsync("DROP TABLE __EFMigrationsHistory");
            db.Sessions.Add(new TrainingSession { Id = id, PlayerId = "veteran" });
            await db.SaveChangesAsync();

            // Real databases of that version have this column added later, nullable and without values
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE Sessions DROP COLUMN EnemiesKilled");
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE Sessions ADD COLUMN EnemiesKilled INTEGER");
        }

        await using (var db = new MobaCoachDbContext(options))
        {
            await DatabaseInitializer.MigrateAsync(db);
            await DatabaseInitializer.MigrateAsync(db); // A second start changes nothing
            Assert.Equal("veteran", (await db.Sessions.SingleAsync(s => s.Id == id)).PlayerId);
            Assert.Empty(await db.AdviceEffectiveness.ToListAsync());
        }

        SqliteConnection.ClearAllPools();
        File.Delete(path);
    }
}

internal static class MigratorExtensions
{
    public static Microsoft.EntityFrameworkCore.Migrations.IMigrator GetInfrastructureMigrator(this DbContext db) =>
        Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions
            .GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>(db.Database);
}
