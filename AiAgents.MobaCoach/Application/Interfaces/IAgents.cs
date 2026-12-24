using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Enums;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Application.Interfaces;

/// <summary>
/// SENSE: Collects current game metrics for analysis.
/// </summary>
public interface IAnalysisAgent
{
    /// <summary>
    /// Collect current metrics from the game state.
    /// </summary>
    Task<GameMetrics> CollectMetricsAsync(GameState state, TrainingSession session, CancellationToken ct);
}

/// <summary>
/// THINK: Selects training drills based on metrics.
/// </summary>
public interface IRecommendationAgent
{
    /// <summary>
    /// Decide which drill to focus on and why.
    /// </summary>
    DrillRecommendation RecommendDrill(GameMetrics metrics, DrillType currentDrill, int iterationsWithoutImprovement);
}

/// <summary>
/// THINK: Adjusts difficulty based on performance.
/// </summary>
public interface IDifficultyAgent
{
    /// <summary>
    /// Evaluate and potentially adjust difficulty level.
    /// </summary>
    DifficultyAdjustment EvaluateDifficulty(
        GameMetrics metrics,
        DifficultyLevel currentLevel,
        DifficultySettings settings,
        int consecutiveGoodEvaluations = 0,
        double gameTime = 0);
}

/// <summary>
/// ACT: Provides real-time advice during gameplay.
/// </summary>
public interface ICoachingAgent
{
    /// <summary>
    /// Generate immediate advice based on current state.
    /// </summary>
    CoachAdviceResult? ProvideAdvice(GameMetrics metrics, GameState state, TrainingSession? session = null);
}

/// <summary>
/// Game state management.
/// </summary>
public interface IGameStateService
{
    /// <summary>
    /// Get current game state for a session.
    /// </summary>
    GameState? GetState(Guid sessionId);

    /// <summary>
    /// Create a new game state.
    /// </summary>
    GameState CreateState(Guid sessionId, DifficultyLevel difficulty);

    /// <summary>
    /// Remove game state.
    /// </summary>
    void RemoveState(Guid sessionId);
}

/// <summary>
/// Session management.
/// </summary>
public interface ISessionService
{
    /// <summary>
    /// Create a new training session.
    /// </summary>
    Task<TrainingSession> CreateSessionAsync(string playerId, CancellationToken ct);

    /// <summary>
    /// Get a session by ID.
    /// </summary>
    Task<TrainingSession?> GetSessionAsync(Guid sessionId, CancellationToken ct);

    /// <summary>
    /// Update a session.
    /// </summary>
    Task UpdateSessionAsync(TrainingSession session, CancellationToken ct);

    /// <summary>
    /// Get active session for a player.
    /// </summary>
    Task<TrainingSession?> GetActiveSessionAsync(string playerId, CancellationToken ct);
}

// ========== DTOs ==========

/// <summary>
/// Result of drill recommendation.
/// </summary>
public record DrillRecommendation
{
    public DrillType RecommendedDrill { get; init; }
    public string Reason { get; init; } = string.Empty;
    public bool IsChange { get; init; }
    public double Confidence { get; init; } = 1.0;
}

/// <summary>
/// Result of difficulty evaluation.
/// </summary>
public record DifficultyAdjustment
{
    public DifficultyLevel NewLevel { get; init; }
    public int Direction { get; init; } // -1, 0, +1
    public string Reason { get; init; } = string.Empty;
    public bool WasAdjusted => Direction != 0;
    public bool IsGoodPerformance { get; init; }
}

/// <summary>
/// Result of coaching advice.
/// </summary>
public record CoachAdviceResult
{
    public string Advice { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
    public AdvicePriority Priority { get; init; } = AdvicePriority.Normal;
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;
    public string AdviceKey { get; init; } = string.Empty; // For tracking effectiveness
    public string TargetMetric { get; init; } = string.Empty; // Which metric this advice targets
}

/// <summary>
/// Priority levels for coach advice.
/// </summary>
public enum AdvicePriority
{
    Low = 0,
    Normal = 1,
    High = 2,
    Urgent = 3
}