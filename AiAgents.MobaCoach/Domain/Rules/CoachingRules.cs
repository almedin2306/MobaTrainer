using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Enums;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Domain.Rules;

/// <summary>
/// How important advice is before any learning is taken into account
/// </summary>
public enum AdvicePriority
{
    Low = 0,
    Normal = 1,
    High = 2,
    Urgent = 3
}

/// <summary>
/// The result a piece of advice is supposed to improve, used to judge whether it worked
/// </summary>
public enum AdviceTarget
{
    LastHit,
    Dodge,
    Positioning,
    Survival
}

/// <summary>
/// Advice that fits the current situation. The coach picks one of the candidates.
/// </summary>
public record AdviceCandidate(
    string Key, string Text, string Reason, AdvicePriority Priority, AdviceTarget Target);

/// <summary>
/// How the last evaluations went
/// </summary>
/// <param name="GoodStreak">Good evaluations in a row</param>
/// <param name="BadStreak">Evaluations in a row in which the player struggled</param>
/// <param name="RequiredStreak">Good evaluations needed to enter the next level</param>
public record DifficultyHistory(int GoodStreak, int BadStreak, int RequiredStreak);

/// <summary>
/// Which way to dodge ("up", "left", ...) and how many cells
/// </summary>
public record DodgeInstruction(string Direction, int Steps);

/// <summary>
/// The knowledge of an experienced MOBA coach: thresholds, drill choice, difficulty and advice.
/// All decisions use recent form (the last 10 minions / skillshots), not lifetime averages.
/// </summary>
public static class CoachingRules
{
    // ========== THRESHOLDS ==========

    public const double LastHitAcceptableThreshold = 60.0;
    public const double LastHitTargetThreshold = 75.0;

    public const double DodgeAcceptableThreshold = 50.0;
    public const double DodgeTargetThreshold = 70.0;

    public const double PositioningAcceptableThreshold = 40.0;
    public const double PositioningTargetThreshold = 60.0;

    /// <summary>
    /// Score gain (in points) that counts as real improvement
    /// </summary>
    public const double SignificantImprovementThreshold = 5.0;

    /// <summary>
    /// Evaluations without progress before the coach tries a different drill
    /// </summary>
    public const int MaxIterationsWithoutImprovement = 2;

    /// <summary>
    /// Seconds to stay with a drill before choosing another, so there is time to improve
    /// </summary>
    public const double MinDrillDuration = 60.0;

    /// <summary>
    /// Seconds between evaluations of drill and difficulty
    /// </summary>
    public const double MetricsEvaluationInterval = 15.0;

    /// <summary>
    /// Seconds between giving advice and judging whether it helped
    /// </summary>
    public const double AdviceOutcomeDelay = 5.0;

    /// <summary>
    /// Outcomes needed before a rate is trusted
    /// </summary>
    public const int MinSamples = 5;

    public const double MinTimeBeforeDifficultyIncrease = 30.0;
    public const int ConsecutiveGoodEvaluationsForIncrease = 2;

    /// <summary>
    /// One bad evaluation can be bad luck; easing off takes two in a row
    /// </summary>
    public const int ConsecutiveBadEvaluationsForDecrease = 2;

    /// <summary>
    /// Good evaluations in a row needed to enter a level. A level that turned out to be too hard asks for
    /// more proof the next time (30 s, then 60 s, then 90 s), so the difficulty settles instead of bouncing.
    /// </summary>
    public static int RequiredStreak(int timesTooHard) =>
        ConsecutiveGoodEvaluationsForIncrease * (1 + Math.Clamp(timesTooHard, 0, 2));

    // ========== DRILL SELECTION ==========

    public static DrillType SelectDrill(
        GameMetrics metrics, DrillType currentDrill, int iterationsWithoutImprovement, double timeInDrill)
    {
        if (currentDrill != DrillType.None && !Cooldown.IsOver(timeInDrill, MinDrillDuration)) return currentDrill;

        if (iterationsWithoutImprovement >= MaxIterationsWithoutImprovement && currentDrill != DrillType.None)
        {
            return GetAlternativeDrill(currentDrill);
        }

        var knowsLastHit = metrics.RecentMinions >= MinSamples;
        var knowsDodge = metrics.RecentSkillshots >= MinSamples;

        // Most critical weakness first
        if (knowsDodge && metrics.RecentDodgePercentage < DodgeAcceptableThreshold) return DrillType.DodgeSkillshot;
        if (knowsLastHit && metrics.RecentLastHitPercentage < LastHitAcceptableThreshold) return DrillType.LastHit;
        if (metrics.PositioningScore < PositioningAcceptableThreshold) return DrillType.Positioning;

        if (knowsLastHit && knowsDodge)
        {
            var onTarget = metrics.RecentLastHitPercentage >= LastHitTargetThreshold
                           && metrics.RecentDodgePercentage >= DodgeTargetThreshold;
            return onTarget ? DrillType.Combined : DrillType.LastHitUnderPressure;
        }

        // The drilled skill is fine and the other one is unknown: play a drill that shows both
        if (currentDrill == DrillType.LastHit && knowsLastHit) return DrillType.LastHitUnderPressure;
        if (currentDrill == DrillType.DodgeSkillshot && knowsDodge) return DrillType.LastHitUnderPressure;

        return currentDrill != DrillType.None ? currentDrill : DrillType.LastHit;
    }

    private static DrillType GetAlternativeDrill(DrillType currentDrill) => currentDrill switch
    {
        DrillType.LastHit => DrillType.DodgeSkillshot,
        DrillType.DodgeSkillshot => DrillType.Positioning,
        DrillType.Positioning => DrillType.LastHit,
        DrillType.LastHitUnderPressure => DrillType.LastHit, // Step back to basics
        DrillType.Combined => DrillType.DodgeSkillshot,
        _ => DrillType.LastHit
    };

    // ========== DIFFICULTY ADJUSTMENT ==========

    /// <summary>
    /// Returns -1 (easier), 0 (keep) or +1 (harder)
    /// </summary>
    /// <param name="history">Streaks including the current evaluation</param>
    public static int ShouldAdjustDifficulty(
        GameMetrics metrics, DifficultyLevel currentLevel, DifficultyHistory history, double gameTime)
    {
        if (!HasEnoughData(metrics)) return 0;

        if (history.BadStreak >= ConsecutiveBadEvaluationsForDecrease && currentLevel > DifficultyLevel.Beginner) return -1;

        // Requiring a streak keeps the difficulty from bouncing up and down
        return history.GoodStreak >= history.RequiredStreak
               && gameTime >= MinTimeBeforeDifficultyIncrease
               && currentLevel < DifficultyLevel.Master
            ? 1
            : 0;
    }

    /// <summary>
    /// Good = on target overall, with no known skill below 50%
    /// </summary>
    public static bool IsGoodPerformance(GameMetrics metrics, double targetSuccessRate) =>
        HasEnoughData(metrics)
        && CalculateSuccessRate(metrics) >= targetSuccessRate
        && (metrics.RecentMinions < MinSamples || metrics.RecentLastHitPercentage >= 50)
        && (metrics.RecentSkillshots < MinSamples || metrics.RecentDodgePercentage >= 50);

    /// <summary>
    /// One bad skill is enough, otherwise a good skill would hide it in the average
    /// </summary>
    public static bool IsStruggling(GameMetrics metrics, double targetSuccessRate) =>
        HasEnoughData(metrics)
        && (CalculateSuccessRate(metrics) < targetSuccessRate - 0.20
            || (metrics.RecentMinions >= MinSamples && metrics.RecentLastHitPercentage < 35)
            || (metrics.RecentSkillshots >= MinSamples && metrics.RecentDodgePercentage < 35));

    public static bool HasEnoughData(GameMetrics metrics) =>
        metrics.RecentMinions >= MinSamples || metrics.RecentSkillshots >= MinSamples;

    private static double CalculateSuccessRate(GameMetrics metrics)
    {
        var rates = new List<double>();
        if (metrics.RecentMinions >= MinSamples) rates.Add(metrics.RecentLastHitPercentage / 100.0);
        if (metrics.RecentSkillshots >= MinSamples) rates.Add(metrics.RecentDodgePercentage / 100.0);
        return rates.Count > 0 ? rates.Average() : 0.5;
    }

    public static DifficultyLevel AdjustDifficulty(DifficultyLevel current, int direction) =>
        (DifficultyLevel)Math.Clamp((int)current + direction, (int)DifficultyLevel.Beginner, (int)DifficultyLevel.Master);

    // ========== ADVICE ==========

    /// <summary>
    /// Lists every piece of advice that fits the situation, most important first.
    /// </summary>
    /// <param name="dodge">How to avoid the next projectile</param>
    public static List<AdviceCandidate> GetAdviceCandidates(GameMetrics metrics, GameState state, DodgeInstruction dodge)
    {
        var hero = state.Hero;
        var advice = new List<AdviceCandidate>();

        void Add(string key, string text, string reason, AdvicePriority priority, AdviceTarget target) =>
            advice.Add(new AdviceCandidate(key, text, reason, priority, target));

        int DistanceTo(Position p) => hero.Position.ManhattanDistanceTo(p);

        // ----- Immediate danger -----
        var timeToImpact = ThreatForecast.EarliestImpact(state, hero.Position);
        if (timeToImpact <= 1.5)
        {
            Add("DodgeSkillshot", $"Move {dodge.Direction}{(dodge.Steps > 1 ? " twice" : "")} now!",
                $"A projectile will hit this cell in {timeToImpact:F1}s", AdvicePriority.Urgent, AdviceTarget.Dodge);

            if (hero.CanUseAbility2)
            {
                Add("DashFromSkillshot", $"Press E + {dodge.Direction.ToUpperInvariant()} to dash away!",
                    $"A projectile will hit this cell in {timeToImpact:F1}s and dash is ready",
                    AdvicePriority.Urgent, AdviceTarget.Dodge);
            }
        }

        var melee = state.Enemies.Where(e => e.IsAlive && e.Type == EnemyType.Melee)
            .MinBy(e => DistanceTo(e.Position));

        if (melee != null && DistanceTo(melee.Position) <= 1)
        {
            var away = DirectionAwayFrom(state, melee.Position);

            Add("FleeFromMelee", $"Move {away} - melee enemy!",
                "A melee enemy is next to you and hits for heavy damage", AdvicePriority.Urgent, AdviceTarget.Survival);

            if (hero.CanUseAbility2)
            {
                Add("DashFromMelee", $"Press E + {away.ToUpperInvariant()} to escape the melee enemy!",
                    "A melee enemy is next to you and dash is ready", AdvicePriority.Urgent, AdviceTarget.Survival);
            }
        }

        // ----- Important -----
        if (metrics.CurrentHealthPercentage < 30 && !hero.Position.IsInSafeZone)
        {
            Add("RetreatLowHealth", "Move to the safe zone (left side)!",
                "Health is critically low. It recovers there after 4s without being hit", AdvicePriority.High, AdviceTarget.Survival);
        }

        if (state.GetLastHittableMinions().FirstOrDefault() is { } ready)
        {
            Add("LastHitNow", $"Press SPACE to last-hit at ({ready.Position.X},{ready.Position.Y})!",
                "One hit kills this minion - don't miss the gold", AdvicePriority.High, AdviceTarget.LastHit);
        }

        if (state.Enemies.FirstOrDefault(e => e.IsAlive && e.Type == EnemyType.Ranged
                                              && hero.IsInAttackRange(e.Position)) is { } ranged)
        {
            Add("AttackRangedEnemy", $"Attack the ranged enemy at ({ranged.Position.X},{ranged.Position.Y})!",
                "It keeps shooting until you kill it (2 hits)", AdvicePriority.High, AdviceTarget.Survival);
        }

        if (melee != null && DistanceTo(melee.Position) is > 1 and <= 4)
        {
            if (hero.CanUseAbility1)
            {
                Add("QAttackMelee", "Press Q to hit the melee enemy at range!",
                    "Damage it before it reaches you", AdvicePriority.High, AdviceTarget.Survival);
            }

            Add("KiteMelee", "Kite the melee enemy: attack, then step away",
                "It only hurts you when it stands on your cell", AdvicePriority.Normal, AdviceTarget.Survival);
        }

        // ----- Opportunities -----
        var farMinion = state.Minions
            .Where(m => m.IsAlive && m.IsLastHittable(hero.AttackDamage) && !hero.IsInAttackRange(m.Position))
            .MinBy(m => DistanceTo(m.Position));

        if (farMinion != null && hero.CanUseAbility1 && DistanceTo(farMinion.Position) <= 4)
        {
            Add("QLastHit", $"Press Q to last-hit the far minion at ({farMinion.Position.X},{farMinion.Position.Y})!",
                "It is out of normal range but Q reaches it", AdvicePriority.Normal, AdviceTarget.LastHit);
        }

        var nextMinion = state.Minions
            .Where(m => m.IsAlive && m.HealthPercentage < 60 && !hero.IsInAttackRange(m.Position))
            .MinBy(m => m.CurrentHealth);

        if (nextMinion != null)
        {
            Add("MoveToLastHit", $"Move towards the minion at ({nextMinion.Position.X},{nextMinion.Position.Y})",
                "Get in range before it can be last-hit", AdvicePriority.Normal, AdviceTarget.LastHit);
        }

        if (hero.Position.IsInDangerZone && !state.GetLastHittableMinions().Any())
        {
            Add("DontOverextend", "Move back - you are too far forward!",
                "There is less time to react to skillshots here", AdvicePriority.Normal, AdviceTarget.Positioning);
        }

        // ----- General tips -----
        if (metrics.RecentSkillshots >= MinSamples && metrics.RecentDodgePercentage < DodgeAcceptableThreshold)
        {
            Add("ImproveDodge", "Watch for red projectiles and step up or down early",
                $"You dodged {metrics.RecentDodgePercentage:F0}% of recent skillshots", AdvicePriority.Low, AdviceTarget.Dodge);
        }

        if (metrics.RecentMinions >= MinSamples && metrics.RecentLastHitPercentage < LastHitAcceptableThreshold)
        {
            Add("ImproveLastHit", "Wait for the yellow glow, then attack",
                $"You last-hit {metrics.RecentLastHitPercentage:F0}% of recent minions", AdvicePriority.Low, AdviceTarget.LastHit);
        }

        return advice;
    }

    private static string DirectionAwayFrom(GameState state, Position threat)
    {
        var hero = state.Hero.Position;
        var best = hero.GetAdjacentPositions()
            .OrderByDescending(p => p.ManhattanDistanceTo(threat))
            .ThenByDescending(p => ThreatForecast.EarliestImpact(state, p) > 1.5) // Not into a projectile
            .ThenBy(p => p.X) // The safe zone is on the left
            .First();

        return DirectionName(best.X - hero.X, best.Y - hero.Y);
    }

    public static string DirectionName(int dx, int dy) => (dx, dy) switch
    {
        (> 0, _) => "right",
        (< 0, _) => "left",
        (_, > 0) => "down",
        (_, < 0) => "up",
        _ => "away"
    };

    // ========== IMPROVEMENT TRACKING ==========

    public static bool HasSignificantImprovement(double currentScore, double previousScore) =>
        currentScore - previousScore >= SignificantImprovementThreshold;

    public static bool ShouldEvaluateMetrics(double gameTime, double lastEvaluationTime) =>
        gameTime - lastEvaluationTime >= MetricsEvaluationInterval;
}
