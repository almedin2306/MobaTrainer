using Microsoft.EntityFrameworkCore;
using AiAgents.MobaCoach.Application.Agents;
using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Application.Runners;
using AiAgents.MobaCoach.Application.Services;
using AiAgents.MobaCoach.Infrastructure;
using AiAgents.MobaCoach.Web.Hubs;
using AiAgents.MobaCoach.Web.Workers;
using Microsoft.Extensions.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);

// ============================================================
// DATABASE CONFIGURATION
// ============================================================
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Data Source=mobacoach.db";

builder.Services.AddDbContext<MobaCoachDbContext>(options =>
    options.UseSqlite(connectionString));

// ============================================================
// APPLICATION SERVICES (Dependency Injection)
// ============================================================

// Agents - implement Sense/Think/Act phases (Singleton - stateless)
builder.Services.AddSingleton<IAnalysisAgent, AnalysisAgent>();
builder.Services.AddSingleton<IRecommendationAgent, RecommendationAgent>();
builder.Services.AddSingleton<IDifficultyAgent, DifficultyAgent>();
builder.Services.AddSingleton<ICoachingAgent, CoachingAgent>();

// Services
builder.Services.AddSingleton<IGameStateService, GameStateService>();
builder.Services.AddScoped<ISessionService, SessionService>();

// Runners - use IServiceProvider to access scoped services
builder.Services.AddSingleton<CoachAgentRunner>(sp => new CoachAgentRunner(
    sp.GetRequiredService<IAnalysisAgent>(),
    sp.GetRequiredService<IRecommendationAgent>(),
    sp.GetRequiredService<IDifficultyAgent>(),
    sp.GetRequiredService<ICoachingAgent>(),
    sp.GetRequiredService<IGameStateService>(),
    sp  // Pass IServiceProvider instead of ISessionService
));

builder.Services.AddSingleton<GameTickRunner>(sp => new GameTickRunner(
    sp.GetRequiredService<IGameStateService>(),
    sp  // Pass IServiceProvider instead of ISessionService
));

// Background worker - drives the tick loop
builder.Services.AddHostedService<GameLoopWorker>();

// ============================================================
// WEB CONFIGURATION
// ============================================================
builder.Services.AddControllers();
builder.Services.AddSignalR();
builder.Services.AddEndpointsApiExplorer();

// CORS for development
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

var app = builder.Build();

// ============================================================
// DATABASE INITIALIZATION
// ============================================================
using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<MobaCoachDbContext>();
    dbContext.Database.EnsureCreated();
}

// ============================================================
// MIDDLEWARE PIPELINE
// ============================================================
app.UseCors();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();

app.MapControllers();
app.MapHub<GameHub>("/gamehub");

// Fallback to index.html for SPA routing
app.MapFallbackToFile("index.html");

Console.WriteLine("===========================================");
Console.WriteLine("  MOBA Training Platform - Coach Agent");
Console.WriteLine("===========================================");
Console.WriteLine($"Database: {connectionString}");
Console.WriteLine("SignalR Hub: /gamehub");
Console.WriteLine("Web UI: http://localhost:5000");
Console.WriteLine("===========================================");

app.Run();