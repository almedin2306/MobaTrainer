using System.Globalization;
using Microsoft.EntityFrameworkCore;
using AiAgents.MobaCoach.Application.Agents;
using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Application.Learning;
using AiAgents.MobaCoach.Application.Sessions;
using AiAgents.MobaCoach.Infrastructure;
using AiAgents.MobaCoach.Web.Hubs;
using AiAgents.MobaCoach.Web.Workers;

// Advice is written in English, so numbers must not follow the language of the server
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;

var builder = WebApplication.CreateBuilder(args);

// ========== DATABASE ==========
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Data Source=mobacoach.db";

builder.Services.AddDbContextFactory<MobaCoachDbContext>(options => options.UseSqlite(connectionString));
builder.Services.AddSingleton<ISessionStore, EfSessionStore>();
builder.Services.AddSingleton<IAdviceStatsStore, EfAdviceStatsStore>();

// ========== AGENTS ==========
// Stateless agents are shared. Everything with memory (coach, learner, game) belongs to one
// session and is created by the SessionCoordinator.
builder.Services.AddSingleton<IAnalysisAgent, AnalysisAgent>();
builder.Services.AddSingleton<IRecommendationAgent, RecommendationAgent>();
builder.Services.AddSingleton<IDifficultyAgent, DifficultyAgent>();
builder.Services.AddSingleton<IDodgePolicy>(_ =>
    (IDodgePolicy?)QLearningDodgePolicy.LoadEmbedded() ?? new HeuristicDodgePolicy());

builder.Services.AddSingleton<LiveSessionRegistry>();
builder.Services.AddSingleton<SessionCoordinator>();

// ========== WEB ==========
builder.Services.AddHostedService<GameLoopWorker>();
builder.Services.AddControllers();
builder.Services.AddSignalR();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<MobaCoachDbContext>>();
    await using var db = await factory.CreateDbContextAsync();
    await DatabaseInitializer.MigrateAsync(db);
}

var cancelled = await app.Services.GetRequiredService<ISessionStore>().CancelUnfinishedAsync(CancellationToken.None);
if (cancelled > 0) app.Logger.LogInformation("Closed {Count} sessions left open by the previous run", cancelled);

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapControllers();
app.MapHub<GameHub>("/gamehub");

app.Logger.LogInformation("Database: {Database}. Dodge policy: {Policy}",
    connectionString, app.Services.GetRequiredService<IDodgePolicy>().Name);

app.Run();

public partial class Program; // Lets the integration tests start the app
