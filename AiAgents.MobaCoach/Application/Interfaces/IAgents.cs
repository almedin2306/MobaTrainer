using AiAgents.MobaCoach.Application.Learning;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Enums;
using AiAgents.MobaCoach.Domain.Rules;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Application.Interfaces;

public interface IAnalysisAgent
{
    GameMetrics CollectMetrics(GameState state, TrainingSession session);
}

public interface IRecommendationAgent
{
    DrillRecommendation RecommendDrill(GameMetrics metrics, DrillType currentDrill, int iterationsWithoutImprovement, double timeInDrill);
}

public interface IDifficultyAgent
{
    DifficultyAdjustment EvaluateDifficulty(
        GameMetrics metrics, DifficultyLevel currentLevel, double targetRate, DifficultyHistory history, double gameTime);
}

public interface ICoachingAgent
{
    CoachAdviceResult? ProvideAdvice(GameMetrics metrics, GameState state, AdviceLearner learner);
}

/// <summary>
/// Stores training sessions
/// </summary>
public interface ISessionStore
{
    Task AddAsync(TrainingSession session, CancellationToken ct);

    /// <summary>
    /// Write the current state of a live session, including new metrics and advice
    /// </summary>
    Task SaveAsync(TrainingSession session, CancellationToken ct);

    Task<TrainingSession?> GetAsync(Guid sessionId, CancellationToken ct);

    Task<List<TrainingSession>> GetRecentAsync(string playerId, int limit, CancellationToken ct);

    /// <summary>
    /// Close sessions left open by a crash or restart; their game state no longer exists
    /// </summary>
    Task<int> CancelUnfinishedAsync(CancellationToken ct);
}

/// <summary>
/// Stores what the coach has learned about each player
/// </summary>
public interface IAdviceStatsStore
{
    Task<List<AdviceEffectiveness>> LoadAsync(string playerId, CancellationToken ct);

    /// <summary>
    /// Add new observations to the stored totals
    /// </summary>
    Task AddAsync(IReadOnlyCollection<AdviceEffectiveness> observations, CancellationToken ct);

    Task ClearAsync(string playerId, CancellationToken ct);
}

// ========== DTOs ==========

public record DrillRecommendation
{
    public DrillType RecommendedDrill { get; init; }
    public string Reason { get; init; } = string.Empty;
    public bool IsChange { get; init; }
    public double Confidence { get; init; } = 1.0;
}

public record DifficultyAdjustment
{
    public DifficultyLevel NewLevel { get; init; }
    public int Direction { get; init; } // -1, 0, +1
    public string Reason { get; init; } = string.Empty;
    public bool WasAdjusted => Direction != 0;
    public bool IsGoodPerformance { get; init; }
    public int GoodStreak { get; init; }
    public int BadStreak { get; init; }
}

public record CoachAdviceResult
{
    public string Advice { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
    public AdvicePriority Priority { get; init; } = AdvicePriority.Normal;
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;
    public string AdviceKey { get; init; } = string.Empty;
    public AdviceTarget Target { get; init; }
    public double Utility { get; init; }
    public double LearnedEffectiveness { get; init; } = 0.5;
}
