using Microsoft.AspNetCore.SignalR;
using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Application.Runners;
using AiAgents.MobaCoach.Web.Hubs;

namespace AiAgents.MobaCoach.Web.Workers;

/// <summary>
/// Background service that drives the game loop.
/// Calls the agent runners at regular intervals and broadcasts results via SignalR.
/// 
/// This is a THIN worker - no game logic here, only orchestration.
/// The actual tick logic is in CoachAgentRunner and GameTickRunner.
/// </summary>
public class GameLoopWorker : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly IHubContext<GameHub> _hubContext;
    private readonly CoachAgentRunner _coachRunner;
    private readonly GameTickRunner _gameRunner;
    private readonly IGameStateService _gameStateService;
    private readonly ILogger<GameLoopWorker> _logger;

    /// <summary>
    /// Tick interval in milliseconds (10 ticks per second)
    /// </summary>
    private const int TickIntervalMs = 100;

    /// <summary>
    /// How often to run the coach agent (every N game ticks)
    /// </summary>
    private const int CoachTickInterval = 3; // Every 300ms for faster feedback

    private int _tickCounter = 0;

    public GameLoopWorker(
        IServiceProvider serviceProvider,
        IHubContext<GameHub> hubContext,
        CoachAgentRunner coachRunner,
        GameTickRunner gameRunner,
        IGameStateService gameStateService,
        ILogger<GameLoopWorker> logger)
    {
        _serviceProvider = serviceProvider;
        _hubContext = hubContext;
        _coachRunner = coachRunner;
        _gameRunner = gameRunner;
        _gameStateService = gameStateService;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("GameLoopWorker started. Tick interval: {TickInterval}ms", TickIntervalMs);

        while (!stoppingToken.IsCancellationRequested)
        {
            var tickStart = DateTime.UtcNow;

            try
            {
                await ProcessTickAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in game loop tick");
            }

            // Calculate how long to wait to maintain consistent tick rate
            var elapsed = DateTime.UtcNow - tickStart;
            var delay = TimeSpan.FromMilliseconds(TickIntervalMs) - elapsed;

            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, stoppingToken);
            }
            else
            {
                _logger.LogWarning("Tick took longer than interval: {Elapsed}ms", elapsed.TotalMilliseconds);
            }
        }

        _logger.LogInformation("GameLoopWorker stopped");
    }

    private async Task ProcessTickAsync(CancellationToken ct)
    {
        _tickCounter++;

        // Check if runners have work
        var hasGameWork = await _gameRunner.HasWorkAsync(ct);

        if (!hasGameWork)
        {
            return; // No active session, nothing to do
        }

        // Create a scope for database access
        using var scope = _serviceProvider.CreateScope();
        var sessionService = scope.ServiceProvider.GetRequiredService<ISessionService>();

        // ============================================================
        // GAME TICK - Run every tick (100ms)
        // Updates game state: positions, collisions, spawning
        // ============================================================
        var gameResult = await _gameRunner.StepAsync(ct);

        if (gameResult != null && gameResult.HadWork)
        {
            // Get session for broadcasting
            var session = await sessionService.GetSessionAsync(gameResult.SessionId, ct);
            var gameState = _gameStateService.GetState(gameResult.SessionId);

            if (session != null)
            {
                // Broadcast game state to all connected clients
                await GameHub.BroadcastGameState(_hubContext, gameResult.SessionId, gameResult, session, gameState);

                // Log significant events
                if (gameResult.LastHits > 0)
                {
                    _logger.LogDebug("Session {SessionId}: {LastHits} last hit(s)",
                        gameResult.SessionId, gameResult.LastHits);
                }

                if (gameResult.SkillshotsHit > 0)
                {
                    _logger.LogDebug("Session {SessionId}: Hit by {Hits} skillshot(s)",
                        gameResult.SessionId, gameResult.SkillshotsHit);
                }
            }
        }

        // ============================================================
        // COACH TICK - Run every N ticks (500ms)
        // Analyzes metrics, makes decisions, provides advice
        // ============================================================
        if (_tickCounter % CoachTickInterval == 0)
        {
            var coachResult = await _coachRunner.StepAsync(ct);

            if (coachResult != null && coachResult.HadWork)
            {
                // Log coach decisions for debugging/demo
                LogCoachDecisions(coachResult);

                // Broadcast coach updates to clients
                await GameHub.BroadcastMetrics(_hubContext, coachResult.SessionId, coachResult);

                // Broadcast detailed decision log for UI
                await GameHub.BroadcastDecisionLog(_hubContext, coachResult.SessionId, coachResult);

                if (coachResult.AdviceGiven)
                {
                    await GameHub.BroadcastCoachAdvice(_hubContext, coachResult.SessionId, coachResult);
                }

                if (coachResult.DrillChanged)
                {
                    await GameHub.BroadcastDrillChange(_hubContext, coachResult.SessionId, coachResult);
                }

                if (coachResult.DifficultyChanged)
                {
                    await GameHub.BroadcastDifficultyChange(_hubContext, coachResult.SessionId, coachResult);
                }
            }
        }
    }

    /// <summary>
    /// Log coach agent decisions for demonstration purposes.
    /// This shows what the agent saw, decided, and why.
    /// </summary>
    private void LogCoachDecisions(Application.DTOs.CoachTickResult result)
    {
        // Only log significant events
        if (!result.DrillChanged && !result.DifficultyChanged && !result.AdviceGiven)
        {
            return;
        }

        _logger.LogInformation(
            "=== COACH AGENT TICK #{TickNumber} ===\n" +
            "  Session: {SessionId}\n" +
            "  Game Time: {GameTime:F1}s\n" +
            "  Current Score: {Score:F1}",
            result.TickNumber,
            result.SessionId,
            result.GameTime,
            result.CurrentScore);

        // SENSE: What the agent saw
        if (result.Metrics != null)
        {
            _logger.LogInformation(
                "  [SENSE] Metrics:\n" +
                "    - Last-Hit %: {LastHit:F1}\n" +
                "    - Dodge %: {Dodge:F1}\n" +
                "    - Positioning: {Positioning:F1}\n" +
                "    - Overall Score: {Overall:F1}",
                result.Metrics.LastHitPercentage,
                result.Metrics.DodgePercentage,
                result.Metrics.PositioningScore,
                result.Metrics.OverallScore);
        }

        // THINK: What it decided
        if (result.DrillChanged && result.DrillRecommendation != null)
        {
            _logger.LogInformation(
                "  [THINK] Drill Change:\n" +
                "    - New Drill: {Drill}\n" +
                "    - Reason: {Reason}\n" +
                "    - Confidence: {Confidence:P0}",
                result.CurrentDrill,
                result.DrillRecommendation.Reason,
                result.DrillRecommendation.Confidence);
        }

        if (result.DifficultyChanged && result.DifficultyAdjustment != null)
        {
            _logger.LogInformation(
                "  [THINK] Difficulty Change:\n" +
                "    - New Level: {Level}\n" +
                "    - Direction: {Direction}\n" +
                "    - Reason: {Reason}",
                result.CurrentDifficulty,
                result.DifficultyAdjustment.Direction > 0 ? "UP" : "DOWN",
                result.DifficultyAdjustment.Reason);
        }

        // ACT: What advice was given
        if (result.AdviceGiven && result.Advice != null)
        {
            _logger.LogInformation(
                "  [ACT] Advice Given:\n" +
                "    - Message: \"{Advice}\"\n" +
                "    - Reason: {Reason}\n" +
                "    - Priority: {Priority}",
                result.Advice.Advice,
                result.Advice.Reason,
                result.Advice.Priority);
        }

        // LEARN: Improvement tracking
        _logger.LogInformation(
            "  [LEARN] Progress:\n" +
            "    - Previous Score: {Previous:F1}\n" +
            "    - Current Score: {Current:F1}\n" +
            "    - Improvement: {Improvement}\n" +
            "    - Iterations Without Improvement: {Iterations}",
            result.PreviousScore,
            result.CurrentScore,
            result.DetectedImprovement ? "YES" : "NO",
            result.IterationsWithoutImprovement);
    }
}