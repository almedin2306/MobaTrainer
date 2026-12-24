using AiAgents.Core.DTOs;
using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Application.Learning;
using AiAgents.MobaCoach.Domain.Entities;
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
    public bool DetectedImprovement { get; set; }

    /// <summary>
    /// Iterations without improvement counter
    /// </summary>
    public int IterationsWithoutImprovement { get; set; }

    /// <summary>
    /// Current overall score
    /// </summary>
    public double CurrentScore { get; set; }

    /// <summary>
    /// Previous score (for comparison)
    /// </summary>
    public double PreviousScore { get; set; }

    /// <summary>
    /// Consecutive good evaluations (for gradual difficulty increase)
    /// </summary>
    public int ConsecutiveGoodEvaluations { get; init; }

    /// <summary>
    /// Advice whose effect was judged in this tick
    /// </summary>
    public IReadOnlyList<AdviceOutcome> LearnedOutcomes { get; set; } = Array.Empty<AdviceOutcome>();

    /// <summary>
    /// Whether drill and difficulty were reconsidered in this tick
    /// </summary>
    public bool WasEvaluation { get; init; }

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
/// Snapshot of the game after one tick; everything the UI needs to draw it
/// </summary>
public class GameTickResult : TickResultBase
{
    public Guid SessionId { get; init; }
    public double GameTime { get; init; }
    public HeroView Hero { get; init; } = new();
    public List<MinionView> Minions { get; init; } = new();
    public List<EnemyView> Enemies { get; init; } = new();
    public List<ProjectileView> Projectiles { get; init; } = new();
    public List<TargetedShotView> EnemyProjectiles { get; init; } = new();
    public List<TargetedShotView> HeroProjectiles { get; init; } = new();
    public StatsView Stats { get; init; } = new();

    public static GameTickResult From(GameState state, TrainingSession session, TimeSpan duration = default)
    {
        var hero = state.Hero;

        return new GameTickResult
        {
            Duration = duration,
            SessionId = session.Id,
            GameTime = state.GameTime,
            Hero = new HeroView
            {
                X = hero.Position.X,
                Y = hero.Position.Y,
                HealthPercentage = hero.HealthPercentage,
                CanAttack = hero.CanAttack,
                Ability1Ready = hero.CanUseAbility1,
                Ability1Cooldown = hero.Ability1CooldownRemaining,
                Ability2Ready = hero.CanUseAbility2,
                Ability2Cooldown = hero.Ability2CooldownRemaining,
                DoubleDashActive = state.DoubleDashActive
            },
            Minions = state.Minions.Select(m => new MinionView(
                m.Id, m.Position.X, m.Position.Y, m.HealthPercentage, m.IsLastHittable(hero.AttackDamage))).ToList(),
            Enemies = state.Enemies.Select(e => new EnemyView(
                e.Id, e.Position.X, e.Position.Y, e.HealthPercentage, e.Type.ToString(), e.CanAttack)).ToList(),
            Projectiles = state.Projectiles.Select(p => new ProjectileView(
                p.Id, p.X, p.Y, p.VelocityX, p.VelocityY, p.Width)).ToList(),
            EnemyProjectiles = state.EnemyProjectiles.Select(p => new TargetedShotView(
                p.Id, p.X, p.Y, p.Target.X, p.Target.Y, false)).ToList(),
            HeroProjectiles = state.HeroProjectiles.Select(p => new TargetedShotView(
                p.Id, p.X, p.Y, p.Target.X, p.Target.Y, p.IsAbilityShot)).ToList(),
            Stats = new StatsView
            {
                LastHits = state.LastHitsThisTick,
                SkillshotsHit = state.SkillshotsHitThisTick,
                SkillshotsDodged = state.SkillshotsDodgedThisTick,
                DamageTaken = state.DamageTakenThisTick,
                Deaths = session.Deaths,
                EnemiesKilled = session.EnemiesKilled,
                TotalLastHits = session.SuccessfulLastHits,
                TotalMinionDeaths = session.TotalMinionDeaths,
                CsPerMinute = session.CsPerMinute
            }
        };
    }
}

public record HeroView
{
    public int X { get; init; }
    public int Y { get; init; }
    public double HealthPercentage { get; init; }
    public bool CanAttack { get; init; }
    public bool Ability1Ready { get; init; }
    public double Ability1Cooldown { get; init; }
    public bool Ability2Ready { get; init; }
    public double Ability2Cooldown { get; init; }
    public bool DoubleDashActive { get; init; }
}

public record MinionView(Guid Id, int X, int Y, double HealthPercentage, bool IsLastHittable);

public record EnemyView(Guid Id, int X, int Y, double HealthPercentage, string Type, bool CanAttack);

public record ProjectileView(Guid Id, double X, double Y, double VelocityX, double VelocityY, double Width);

public record TargetedShotView(Guid Id, double X, double Y, double TargetX, double TargetY, bool IsAbilityShot);

public record StatsView
{
    // This tick
    public int LastHits { get; init; }
    public int SkillshotsHit { get; init; }
    public int SkillshotsDodged { get; init; }
    public int DamageTaken { get; init; }

    // Whole session
    public int Deaths { get; init; }
    public int EnemiesKilled { get; init; }
    public int TotalLastHits { get; init; }
    public int TotalMinionDeaths { get; init; }
    public double CsPerMinute { get; init; }
}
