using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Enums;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Domain.Rules;

/// <summary>
/// Business rules for coaching decisions.
/// These rules determine when to change drills, adjust difficulty, and give advice.
/// ALL decision thresholds and logic MUST be here, NOT in the Web layer.
/// </summary>
public static class CoachingRules
{
    // ========== THRESHOLDS ==========

    /// <summary>
    /// Minimum last-hit percentage considered "acceptable"
    /// </summary>
    public const double LastHitAcceptableThreshold = 60.0;

    /// <summary>
    /// Target last-hit percentage for advancement
    /// </summary>
    public const double LastHitTargetThreshold = 75.0;

    /// <summary>
    /// Minimum dodge percentage considered "acceptable"
    /// </summary>
    public const double DodgeAcceptableThreshold = 50.0;

    /// <summary>
    /// Target dodge percentage for advancement
    /// </summary>
    public const double DodgeTargetThreshold = 70.0;

    /// <summary>
    /// Minimum positioning score considered "acceptable"
    /// </summary>
    public const double PositioningAcceptableThreshold = 40.0;

    /// <summary>
    /// Target positioning score for advancement
    /// </summary>
    public const double PositioningTargetThreshold = 60.0;

    /// <summary>
    /// Number of iterations without improvement before changing strategy
    /// </summary>
    public const int MaxIterationsWithoutImprovement = 2; // Change faster if not improving

    /// <summary>
    /// Minimum improvement considered "significant"
    /// </summary>
    public const double SignificantImprovementThreshold = 5.0;

    /// <summary>
    /// Time interval for metrics evaluation (seconds)
    /// </summary>
    public const double MetricsEvaluationInterval = 15.0; // Evaluate every 15 seconds for faster feedback

    // ========== DRILL SELECTION ==========

    /// <summary>
    /// Determine which drill to focus on based on current metrics.
    /// Returns the drill that addresses the player's weakest area.
    /// </summary>
    public static DrillType SelectDrill(GameMetrics metrics, DrillType currentDrill, int iterationsWithoutImprovement)
    {
        // If stuck on current drill, try something different
        if (iterationsWithoutImprovement >= MaxIterationsWithoutImprovement && currentDrill != DrillType.None)
        {
            return GetAlternativeDrill(currentDrill, metrics);
        }

        // Determine weakest area
        var lastHitScore = metrics.LastHitPercentage;
        var dodgeScore = metrics.DodgePercentage;
        var positioningScore = metrics.PositioningScore;

        // Priority: address the most critical weakness first
        if (dodgeScore < DodgeAcceptableThreshold && metrics.TotalSkillshotsFired > 5)
        {
            return DrillType.DodgeSkillshot;
        }

        if (lastHitScore < LastHitAcceptableThreshold && metrics.TotalMinionDeaths > 5)
        {
            return DrillType.LastHit;
        }

        if (positioningScore < PositioningAcceptableThreshold)
        {
            return DrillType.Positioning;
        }

        // If all basics are acceptable, try combined or pressure drills
        if (lastHitScore >= LastHitAcceptableThreshold && dodgeScore >= DodgeAcceptableThreshold)
        {
            return DrillType.LastHitUnderPressure;
        }

        // Default: continue current drill or start with last-hitting
        return currentDrill != DrillType.None ? currentDrill : DrillType.LastHit;
    }

    /// <summary>
    /// Get an alternative drill when current one isn't working
    /// </summary>
    private static DrillType GetAlternativeDrill(DrillType currentDrill, GameMetrics metrics)
    {
        return currentDrill switch
        {
            DrillType.LastHit => DrillType.DodgeSkillshot,
            DrillType.DodgeSkillshot => DrillType.Positioning,
            DrillType.Positioning => DrillType.LastHit,
            DrillType.LastHitUnderPressure => DrillType.LastHit, // Step back to basics
            DrillType.Combined => DrillType.DodgeSkillshot,
            _ => DrillType.LastHit
        };
    }

    // ========== DIFFICULTY ADJUSTMENT ==========

    /// <summary>
    /// Minimum game time (seconds) before difficulty can increase
    /// </summary>
    public const double MinTimeBeforeDifficultyIncrease = 30.0;

    /// <summary>
    /// Minimum samples needed before adjusting difficulty
    /// </summary>
    public const int MinSamplesForDifficultyChange = 5;

    /// <summary>
    /// Consecutive good evaluations needed before increasing difficulty
    /// </summary>
    public const int ConsecutiveGoodEvaluationsForIncrease = 2;

    /// <summary>
    /// Determine if difficulty should be adjusted and in which direction.
    /// Returns: -1 (decrease), 0 (no change), +1 (increase)
    /// Uses gradual increase when player consistently performs well.
    /// </summary>
    public static int ShouldAdjustDifficulty(
        GameMetrics metrics,
        DifficultyLevel currentLevel,
        double targetSuccessRate,
        int consecutiveGoodEvaluations = 0,
        double gameTime = 0)
    {
        // Need enough samples before making decisions
        var hasEnoughLastHitData = metrics.TotalMinionDeaths >= MinSamplesForDifficultyChange;
        var hasEnoughDodgeData = metrics.TotalSkillshotsFired >= MinSamplesForDifficultyChange;

        if (!hasEnoughLastHitData && !hasEnoughDodgeData)
        {
            return 0; // Not enough data yet
        }

        // Calculate current success rate
        var successRate = CalculateSuccessRate(metrics);

        // Check individual metrics
        var lastHitGood = !hasEnoughLastHitData || metrics.LastHitPercentage >= 50;
        var dodgeGood = !hasEnoughDodgeData || metrics.DodgePercentage >= 50;
        var lastHitExcellent = hasEnoughLastHitData && metrics.LastHitPercentage >= 70;
        var dodgeExcellent = hasEnoughDodgeData && metrics.DodgePercentage >= 70;
        var lastHitTerrible = hasEnoughLastHitData && metrics.LastHitPercentage < 35;
        var dodgeTerrible = hasEnoughDodgeData && metrics.DodgePercentage < 35;

        // === DECREASE DIFFICULTY ===
        if (currentLevel > DifficultyLevel.Beginner)
        {
            // Decrease if average is way below target
            if (successRate < targetSuccessRate - 0.20)
            {
                return -1;
            }

            // Decrease if any individual metric is terrible
            if (lastHitTerrible || dodgeTerrible)
            {
                return -1;
            }
        }

        // === INCREASE DIFFICULTY ===
        if (currentLevel < DifficultyLevel.Master && gameTime >= MinTimeBeforeDifficultyIncrease)
        {
            // Check if player is doing well overall
            var isDoingWell = successRate >= targetSuccessRate + 0.05;
            var hasGoodIndividualMetrics = lastHitGood && dodgeGood;
            var hasExcellentMetrics = lastHitExcellent || dodgeExcellent;

            // Gradual increase: need consecutive good evaluations
            if (isDoingWell && hasGoodIndividualMetrics)
            {
                // If excellent in at least one area, increase faster
                if (hasExcellentMetrics && consecutiveGoodEvaluations >= 1)
                {
                    return +1;
                }

                // Normal increase after consecutive good evaluations
                if (consecutiveGoodEvaluations >= ConsecutiveGoodEvaluationsForIncrease)
                {
                    return +1;
                }
            }
        }

        return 0; // No change needed
    }

    /// <summary>
    /// Check if current metrics qualify as "good" for tracking consecutive evaluations
    /// </summary>
    public static bool IsGoodPerformance(GameMetrics metrics, double targetSuccessRate)
    {
        var successRate = CalculateSuccessRate(metrics);
        var hasEnoughData = metrics.TotalMinionDeaths >= MinSamplesForDifficultyChange ||
                           metrics.TotalSkillshotsFired >= MinSamplesForDifficultyChange;

        if (!hasEnoughData) return false;

        return successRate >= targetSuccessRate;
    }

    /// <summary>
    /// Calculate overall success rate from metrics
    /// </summary>
    private static double CalculateSuccessRate(GameMetrics metrics)
    {
        var rates = new List<double>();

        if (metrics.TotalMinionDeaths > 0)
        {
            rates.Add(metrics.LastHitPercentage / 100.0);
        }

        if (metrics.TotalSkillshotsFired > 0)
        {
            rates.Add(metrics.DodgePercentage / 100.0);
        }

        return rates.Any() ? rates.Average() : 0.5;
    }

    /// <summary>
    /// Get the next difficulty level (up or down)
    /// </summary>
    public static DifficultyLevel AdjustDifficulty(DifficultyLevel current, int direction)
    {
        var newLevel = (int)current + direction;
        return (DifficultyLevel)Math.Clamp(newLevel, (int)DifficultyLevel.Beginner, (int)DifficultyLevel.Master);
    }

    // ========== ADVICE GENERATION ==========

    /// <summary>
    /// Generate real-time advice based on current game state and metrics.
    /// Returns (advice text, reason, priority, adviceKey, targetMetric).
    /// AdviceKey is used for tracking effectiveness.
    /// TargetMetric indicates which metric this advice should improve.
    /// </summary>
    public static (string Advice, string Reason, AdvicePriority Priority, string AdviceKey, string TargetMetric)? GenerateAdvice(GameMetrics metrics, GameState state)
    {
        // Priority 1: Immediate danger - enemy in melee range
        var meleeEnemy = state.Enemies
            .Where(e => e.IsAlive && e.Type == EnemyType.Melee)
            .Where(e => e.Position.ManhattanDistanceTo(state.Hero.Position) <= 1)
            .FirstOrDefault();

        if (meleeEnemy != null)
        {
            if (state.Hero.CanUseAbility2)
            {
                var safestDirection = FindSafestMoveDirection(state);
                return ($"Press E + {safestDirection.ToUpper()} to escape melee enemy!",
                        "Melee enemy is adjacent - dash away!",
                        AdvicePriority.Urgent,
                        "DashFromMelee",
                        "Dodge");
            }
            return ("Move away from melee enemy NOW!",
                    "Melee enemy will deal heavy damage!",
                    AdvicePriority.Urgent,
                    "FleeFromMelee",
                    "Dodge");
        }

        // Priority 2: Immediate danger - skillshot incoming
        var threateningProjectiles = state.GetThreateningProjectiles().ToList();
        if (threateningProjectiles.Any())
        {
            var safestDirection = FindSafestMoveDirection(state);

            if (state.Hero.CanUseAbility2)
            {
                var closestThreat = threateningProjectiles.Min(p =>
                    state.Hero.Position.EuclideanDistanceTo(p.GridPosition));
                if (closestThreat < 3)
                {
                    return ($"Press E + {safestDirection.ToUpper()} to dash away!",
                            "Use double dash to escape incoming skillshot",
                            AdvicePriority.Urgent,
                            "DashFromSkillshot",
                            "Dodge");
                }
            }

            return ($"Move {safestDirection} now!",
                    "Incoming skillshot detected - dodge it!",
                    AdvicePriority.Urgent,
                    "DodgeSkillshot",
                    "Dodge");
        }

        // Priority 3: Enemy projectile incoming
        var enemyProjectiles = state.EnemyProjectiles.Where(p => p.IsActive).ToList();
        if (enemyProjectiles.Any())
        {
            var closest = enemyProjectiles
                .Min(p => state.Hero.Position.EuclideanDistanceTo(new Position((int)p.X, (int)p.Y)));
            if (closest < 3)
            {
                var safestDirection = FindSafestMoveDirection(state);
                return ($"Dodge {safestDirection}! Enemy attack incoming!",
                        "Ranged enemy projectile approaching",
                        AdvicePriority.Urgent,
                        "DodgeEnemyProjectile",
                        "Dodge");
            }
        }

        // Priority 4: Health warning
        if (metrics.CurrentHealthPercentage < 30)
        {
            return ("Move to safe zone (left side)!",
                    "Health critically low - avoid damage",
                    AdvicePriority.High,
                    "RetreatLowHealth",
                    "Health");
        }

        // Priority 5: Enemy threat - ranged enemy in range
        var rangedEnemy = state.Enemies
            .Where(e => e.IsAlive && e.Type == EnemyType.Ranged)
            .Where(e => e.IsInAttackRange(state.Hero.Position))
            .FirstOrDefault();

        if (rangedEnemy != null && state.Hero.CanAttack)
        {
            return ($"Attack the ranged enemy at ({rangedEnemy.Position.X},{rangedEnemy.Position.Y})!",
                    "Kill ranged enemy before it damages you (2 hits needed)",
                    AdvicePriority.High,
                    "AttackRangedEnemy",
                    "Positioning");
        }

        // Priority 6: Approaching melee enemy
        var approachingMelee = state.Enemies
            .Where(e => e.IsAlive && e.Type == EnemyType.Melee)
            .Where(e => e.Position.ManhattanDistanceTo(state.Hero.Position) <= 3)
            .FirstOrDefault();

        if (approachingMelee != null)
        {
            if (state.Hero.CanUseAbility1)
            {
                return ($"Press Q to hit melee enemy at range!",
                        "Use long-range attack on approaching melee (3-4 hits needed)",
                        AdvicePriority.High,
                        "QAttackMelee",
                        "Positioning");
            }
            return ($"Kite the melee enemy! Attack then move away.",
                    "Keep distance from melee - they hit hard!",
                    AdvicePriority.Medium,
                    "KiteMelee",
                    "Positioning");
        }

        // Priority 7: Last-hit opportunity
        var lastHittable = state.GetLastHittableMinions().FirstOrDefault();
        if (lastHittable != null)
        {
            return ($"Press SPACE to last-hit at ({lastHittable.Position.X},{lastHittable.Position.Y})!",
                    "Minion is in execute range - don't miss the gold!",
                    AdvicePriority.High,
                    "LastHitNow",
                    "LastHit");
        }

        // Priority 8: Remote last-hit opportunity with Ability 1
        if (state.Hero.CanUseAbility1)
        {
            var remoteTarget = state.Minions
                .Where(m => m.IsAlive && m.IsEnemy)
                .Where(m => state.Hero.Position.ManhattanDistanceTo(m.Position) <= 4)
                .Where(m => state.Hero.Position.ManhattanDistanceTo(m.Position) > state.Hero.AttackRange)
                .Where(m => m.IsLastHittable(state.Hero.AttackDamage))
                .FirstOrDefault();

            if (remoteTarget != null)
            {
                return ($"Press Q to long-range last-hit minion at ({remoteTarget.Position.X},{remoteTarget.Position.Y})!",
                        "Use ability to secure distant CS",
                        AdvicePriority.Medium,
                        "QLastHit",
                        "LastHit");
            }
        }

        // Priority 9: Prepare for upcoming last-hit
        var almostLastHittable = state.Minions
            .Where(m => m.IsAlive && m.IsEnemy)
            .Where(m => m.HealthPercentage < 50 && m.HealthPercentage > 20)
            .OrderBy(m => m.CurrentHealth)
            .FirstOrDefault();

        if (almostLastHittable != null && !state.Hero.IsInAttackRange(almostLastHittable.Position))
        {
            return ($"Move towards minion at ({almostLastHittable.Position.X},{almostLastHittable.Position.Y})",
                    "Get in range for upcoming last-hit opportunity",
                    AdvicePriority.Low,
                    "MoveToLastHit",
                    "LastHit");
        }

        // Priority 10: Positioning advice
        if (state.Hero.Position.IsInDangerZone && !state.GetLastHittableMinions().Any())
        {
            return ("Move back - too far forward!",
                    "Overextended position increases death risk",
                    AdvicePriority.Medium,
                    "DontOverextend",
                    "Positioning");
        }

        // Priority 11: General skill tips based on weakest area
        if (metrics.GameTimeSeconds > 10)
        {
            if (metrics.DodgePercentage < DodgeAcceptableThreshold && metrics.TotalSkillshotsFired > 3)
            {
                return ("Focus on watching for red projectiles and moving away!",
                        $"Dodge rate is {metrics.DodgePercentage:F0}% - needs improvement",
                        AdvicePriority.Low,
                        "ImproveDodge",
                        "Dodge");
            }

            if (metrics.LastHitPercentage < LastHitAcceptableThreshold && metrics.TotalMinionDeaths > 3)
            {
                return ("Wait for minions to get low (yellow glow) before attacking!",
                        $"Last-hit rate is {metrics.LastHitPercentage:F0}% - be more patient",
                        AdvicePriority.Low,
                        "ImproveLastHit",
                        "LastHit");
            }
        }

        // No urgent advice needed
        return null;
    }

    /// <summary>
    /// Advice priority levels
    /// </summary>
    public enum AdvicePriority
    {
        Low,
        Medium,
        High,
        Urgent
    }

    /// <summary>
    /// Find the safest direction to move to avoid threats
    /// </summary>
    private static string FindSafestMoveDirection(GameState state)
    {
        var hero = state.Hero;
        var adjacentPositions = hero.Position.GetAdjacentPositions().ToList();

        // Score each position based on distance from threats
        Position bestPosition = hero.Position;
        double bestScore = double.MinValue;

        foreach (var pos in adjacentPositions)
        {
            var score = 0.0;

            foreach (var projectile in state.Projectiles.Where(p => p.IsActive))
            {
                score += pos.EuclideanDistanceTo(projectile.GridPosition);
            }

            // Prefer moving towards safe zone
            if (pos.IsInSafeZone) score += 5;

            if (score > bestScore)
            {
                bestScore = score;
                bestPosition = pos;
            }
        }

        // Determine direction
        var dx = bestPosition.X - hero.Position.X;
        var dy = bestPosition.Y - hero.Position.Y;

        return (dx, dy) switch
        {
            ( > 0, _) => "right",
            ( < 0, _) => "left",
            (_, > 0) => "down",
            (_, < 0) => "up",
            _ => "away"
        };
    }

    // ========== IMPROVEMENT TRACKING ==========

    /// <summary>
    /// Check if there has been significant improvement since last evaluation
    /// </summary>
    public static bool HasSignificantImprovement(double currentScore, double previousScore)
    {
        return currentScore - previousScore >= SignificantImprovementThreshold;
    }

    /// <summary>
    /// Determine if it's time to evaluate metrics
    /// </summary>
    public static bool ShouldEvaluateMetrics(double gameTime, double lastEvaluationTime)
    {
        return gameTime - lastEvaluationTime >= MetricsEvaluationInterval;
    }
}