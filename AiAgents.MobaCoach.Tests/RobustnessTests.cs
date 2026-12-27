using AiAgents.MobaCoach.Application.Agents;
using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Application.Learning;
using AiAgents.MobaCoach.Application.Sessions;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace AiAgents.MobaCoach.Tests;

/// <summary>
/// What happens when the database is busy or a request is aborted half-way
/// </summary>
public class RobustnessTests
{
    private class UnreliableStore : ISessionStore
    {
        public bool IsBroken { get; set; }
        public List<TrainingSession> Saved { get; } = new();

        public Task AddAsync(TrainingSession session, CancellationToken ct) => Task.CompletedTask;

        public Task SaveAsync(TrainingSession session, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (IsBroken) throw new IOException("database is locked");
            Saved.Add(session);
            return Task.CompletedTask;
        }

        public Task<TrainingSession?> GetAsync(Guid sessionId, CancellationToken ct) => Task.FromResult<TrainingSession?>(null);
        public Task<List<TrainingSession>> GetRecentAsync(string playerId, int limit, CancellationToken ct) => Task.FromResult(new List<TrainingSession>());
        public Task<int> CancelUnfinishedAsync(CancellationToken ct) => Task.FromResult(0);
    }

    private readonly UnreliableStore _store = new();
    private readonly LiveSessionRegistry _registry = new();
    private readonly SessionCoordinator _coordinator;

    public RobustnessTests() => _coordinator = new SessionCoordinator(_registry, _store, new MemoryAdviceStore(),
        new HeuristicDodgePolicy(), new AnalysisAgent(), new RecommendationAgent(), new DifficultyAgent());

    [Fact]
    public async Task Stopping_again_after_a_failed_save_still_saves_the_session()
    {
        var live = await _coordinator.CreateAsync("anna", false, default);
        await _coordinator.StartAsync(live, default);
        _store.Saved.Clear();

        _store.IsBroken = true;
        await Assert.ThrowsAsync<IOException>(() => _coordinator.StopAsync(live, default));

        _store.IsBroken = false;
        await _coordinator.StopAsync(live, default);

        Assert.Single(_store.Saved);
        Assert.Empty(_registry.All);
    }

    [Fact]
    public async Task Parallel_sessions_of_one_player_do_not_lose_what_was_learned()
    {
        var path = Path.Combine(Path.GetTempPath(), $"moba-parallel-{Guid.NewGuid():N}.db");
        var options = new DbContextOptionsBuilder<MobaCoachDbContext>().UseSqlite($"Data Source={path}").Options;
        await using (var db = new MobaCoachDbContext(options)) await db.Database.MigrateAsync();

        var store = new EfAdviceStatsStore(new Factory(options));
        await Task.WhenAll(Enumerable.Range(0, 40).Select(_ => Task.Run(() => store.AddAsync(
            new[] { new AdviceEffectiveness { PlayerId = "p", AdviceKey = "k", TimesGiven = 2, TimesEffective = 1 } }, default))));

        var row = Assert.Single(await store.LoadAsync("p", default));
        Assert.Equal((80, 40), (row.TimesGiven, row.TimesEffective));

        SqliteConnection.ClearAllPools();
        File.Delete(path);
    }

    private class Factory : IDbContextFactory<MobaCoachDbContext>
    {
        private readonly DbContextOptions<MobaCoachDbContext> _options;
        public Factory(DbContextOptions<MobaCoachDbContext> options) => _options = options;
        public MobaCoachDbContext CreateDbContext() => new(_options);
    }
}
