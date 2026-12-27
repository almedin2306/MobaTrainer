using Microsoft.AspNetCore.SignalR;
using AiAgents.MobaCoach.Application.DTOs;
using AiAgents.MobaCoach.Application.Sessions;
using AiAgents.MobaCoach.Web.Hubs;

namespace AiAgents.MobaCoach.Web.Workers;

/// <summary>
/// Ticks every running session ten times per second and sends the results to the browsers.
/// Only schedules and transports; what a tick does is decided in the application layer.
/// </summary>
public class GameLoopWorker : BackgroundService
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(100);
    private const int CleanupEveryTicks = 600; // One minute

    private readonly LiveSessionRegistry _registry;
    private readonly SessionCoordinator _coordinator;
    private readonly IHubContext<GameHub> _hub;
    private readonly ILogger<GameLoopWorker> _logger;

    public GameLoopWorker(
        LiveSessionRegistry registry,
        SessionCoordinator coordinator,
        IHubContext<GameHub> hub,
        ILogger<GameLoopWorker> logger)
    {
        _registry = registry;
        _coordinator = coordinator;
        _hub = hub;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // PeriodicTimer keeps a steady rhythm regardless of how long a tick takes
        using var timer = new PeriodicTimer(TickInterval);
        var ticks = 0L;

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                // Do not wait for the ticks: one stalled browser would freeze the game of everybody else.
                // A session whose previous tick is still being sent simply skips this one
                foreach (var live in _registry.All.Where(s => s.IsRunning && s.CurrentTick.IsCompleted))
                {
                    live.CurrentTick = TickAsync(live, stoppingToken);
                }

                if (++ticks % CleanupEveryTicks == 0) await CleanUpAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown
        }
    }

    /// <summary>
    /// Finish open sessions on shutdown, so that no progress is lost
    /// </summary>
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);

        foreach (var live in _registry.All.ToList())
        {
            try
            {
                await _coordinator.StopAsync(live, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not save session {SessionId} on shutdown", live.Session.Id);
            }
        }
    }

    private async Task CleanUpAsync(CancellationToken ct)
    {
        try
        {
            await _coordinator.StopAbandonedAsync(ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // An exception that leaves ExecuteAsync shuts down the whole server. Try again in a minute
            _logger.LogError(ex, "Could not close abandoned sessions");
        }
    }

    private async Task TickAsync(LiveSession live, CancellationToken ct)
    {
        try
        {
            var tick = await _coordinator.TickAsync(live, ct);
            if (tick == null) return;

            await GameHub.BroadcastAsync(_hub, tick, ct);
            if (tick.Coach is { } coach) Log(coach);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Normal shutdown
        }
        catch (Exception ex)
        {
            // A problem in one session must not stop the others
            _logger.LogError(ex, "Tick failed in session {SessionId}", live.Session.Id);
        }
    }

    private void Log(CoachTickResult c)
    {
        if (c.DrillChanged || c.DifficultyChanged)
        {
            _logger.LogInformation("[THINK] {Time:F0}s score {Score:F0} | {Drill} | {Difficulty}",
                c.GameTime, c.CurrentScore, c.DrillRecommendation?.Reason, c.DifficultyAdjustment?.Reason);
        }

        if (c.Advice != null)
        {
            _logger.LogDebug("[ACT] {Time:F0}s {Advice}", c.GameTime, c.Advice.Advice);
        }

        foreach (var outcome in c.LearnedOutcomes)
        {
            _logger.LogDebug("[LEARN] {Time:F0}s {Key} {Result}",
                c.GameTime, outcome.AdviceKey, outcome.WasEffective ? "helped" : "did not help");
        }
    }
}
