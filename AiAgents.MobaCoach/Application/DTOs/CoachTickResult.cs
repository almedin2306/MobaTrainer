using AiAgents.Core.DTOs;
using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Domain.Enums;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Application.DTOs;

/// <summary>
/// Result of one tick of the Coach Agent Runner.
/// Contains everything that happened during the tick for logging/UI.
/// </summary>
public class CoachTickResult : TickResultBase
{
    /// <summary>
    /// Session ID this tick belongs to
    /// </summary>
    public Guid SessionId { get; init; }

    /// <summary>
    /// Current game time
    /// </summary>
    public double GameTime { get; init; }

    /// <summary>
    /// Tick number within the session
    /// </summary>
    public long TickNumber { get; init; }

    // ========== SENSE PHASE DATA ==========

    /// <summary>
    /// Metrics collected in this tick
    /// </summary>
    public GameMetrics? Metrics { get; init; }

    // ========== THINK PHASE DATA ==========

    /// <summary>
    /// Drill recommendation made this tick (if any)
    /// </summary>
    public DrillRecommendation? DrillRecommendation { get; init; }

    /// <summary>
    /// Difficulty adjustment made this tick (if any)
    /// </summary>
    public DifficultyAdjustment? DifficultyAdjustment { get; init; }

    // ========== ACT PHASE DATA ==========

    /// <summary>
    /// Current drill type
    /// </summary>
    public DrillType CurrentDrill { get; init; }

    /// <summary>
    /// Current difficulty level
    /// </summary>
    public DifficultyLevel CurrentDifficulty { get; init; }

    /// <summary>
    /// Advice provided this tick (if any)
    /// </summary>
    public CoachAdviceResult? Advice { get; init; }

    // ========== LEARN PHASE DATA ==========

    /// <summary>
    /// Whether improvement was detected this tick
    /// </summary>
    public bool DetectedImprovement { get; init; }

    /// <summary>
    /// Iterations without improvement counter
    /// </summary>
    public int IterationsWithoutImprovement { get; init; }

    /// <summary>
    /// Current overall score
    /// </summary>
    public double CurrentScore { get; init; }

    /// <summary>
    /// Previous score (for comparison)
    /// </summary>
    public double PreviousScore { get; init; }

    /// <summary>
    /// Consecutive good evaluations (for gradual difficulty increase)
    /// </summary>
    public int ConsecutiveGoodEvaluations { get; init; }

    // ========== GAME STATE SUMMARY ==========

    /// <summary>
    /// Hero's current position
    /// </summary>
    public Position HeroPosition { get; init; }

    /// <summary>
    /// Hero's current health percentage
    /// </summary>
    public double HeroHealthPercentage { get; init; }

    /// <summary>
    /// Number of active minions
    /// </summary>
    public int ActiveMinions { get; init; }

    /// <summary>
    /// Number of active projectiles
    /// </summary>
    public int ActiveProjectiles { get; init; }

    // ========== EVENT FLAGS ==========

    /// <summary>
    /// Whether drill changed this tick
    /// </summary>
    public bool DrillChanged { get; init; }

    /// <summary>
    /// Whether difficulty changed this tick
    /// </summary>
    public bool DifficultyChanged { get; init; }

    /// <summary>
    /// Whether advice was given this tick
    /// </summary>
    public bool AdviceGiven { get; init; }

    /// <summary>
    /// Create a summary string for logging
    /// </summary>
    public string ToSummary()
    {
        var parts = new List<string>
        {
            $"Tick #{TickNumber}",
            $"Time: {GameTime:F1}s",
            $"Drill: {CurrentDrill}",
            $"Difficulty: {CurrentDifficulty}",
            $"Score: {CurrentScore:F1}"
        };

        if (DrillChanged)
        {
            parts.Add($"[DRILL CHANGED: {DrillRecommendation?.Reason}]");
        }

        if (DifficultyChanged)
        {
            parts.Add($"[DIFFICULTY CHANGED: {DifficultyAdjustment?.Reason}]");
        }

        if (AdviceGiven && Advice != null)
        {
            parts.Add($"[ADVICE: {Advice.Advice}]");
        }

        return string.Join(" | ", parts);
    }
}

/// <summary>
/// Result of a game state update tick.
/// </summary>
public class GameTickResult : TickResultBase
{
    public Guid SessionId { get; init; }
    public double GameTime { get; init; }
    public Position HeroPosition { get; init; }
    public double HeroHealth { get; init; }
    public int MinionsKilled { get; init; }
    public int LastHits { get; init; }
    public int SkillshotsHit { get; init; }
    public int SkillshotsDodged { get; init; }
    public int DamageTaken { get; init; }
    public List<MinionState> Minions { get; init; } = new();
    public List<ProjectileState> Projectiles { get; init; } = new();
    public List<HeroProjectileState> HeroProjectiles { get; init; } = new();
    public List<EnemyState> Enemies { get; init; } = new();
    public List<EnemyProjectileState> EnemyProjectiles { get; init; } = new();
    public int EnemiesKilled { get; init; }
}

/// <summary>
/// Simplified minion state for UI
/// </summary>
public record MinionState
{
    public Guid Id { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
    public double HealthPercentage { get; init; }
    public bool IsLastHittable { get; init; }
}

/// <summary>
/// Simplified enemy state for UI
/// </summary>
public record EnemyState
{
    public Guid Id { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
    public double HealthPercentage { get; init; }
    public string Type { get; init; } = "Ranged";
    public bool CanAttack { get; init; }
}

/// <summary>
/// Simplified projectile state for UI (enemy skillshots)
/// </summary>
public record ProjectileState
{
    public Guid Id { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double VelocityX { get; init; }
    public double VelocityY { get; init; }
    public double Width { get; init; }
}

/// <summary>
/// Simplified enemy projectile state for UI (ranged enemy attacks)
/// </summary>
public record EnemyProjectileState
{
    public Guid Id { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double TargetX { get; init; }
    public double TargetY { get; init; }
}

/// <summary>
/// Simplified hero projectile state for UI (player attacks)
/// </summary>
public record HeroProjectileState
{
    public Guid Id { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double TargetX { get; init; }
    public double TargetY { get; init; }
    public bool IsAbilityShot { get; init; }
}