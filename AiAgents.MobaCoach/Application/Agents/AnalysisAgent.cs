using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Application.Agents;

/// <summary>
/// SENSE phase agent: Collects and packages game metrics.
/// This agent observes the current state and produces a GameMetrics percept.
/// </summary>
public class AnalysisAgent : IAnalysisAgent
{
    /// <summary>
    /// Collect current metrics from game state and session history.
    /// This is the SENSE phase - it reads the environment and packages data.
    /// </summary>
    public Task<GameMetrics> CollectMetricsAsync(GameState state, TrainingSession session, CancellationToken ct)
    {
        // Calculate positioning score based on current position and threats
        var positioningScore = CalculatePositioningScore(state);

        // Calculate safe zone time (simplified - based on current position)
        var safeZoneTime = state.Hero.Position.IsInSafeZone ? 100.0 :
                          state.Hero.Position.IsInDangerZone ? 0.0 : 50.0;

        // Calculate cooldown waste
        var cooldownWaste = CalculateCooldownWaste(state, session);

        var metrics = new GameMetrics
        {
            SessionId = session.Id,
            Timestamp = DateTime.UtcNow,
            GameTimeSeconds = session.GameTimeSeconds,

            // Last-hit metrics from session
            TotalMinionDeaths = session.TotalMinionDeaths,
            SuccessfulLastHits = session.SuccessfulLastHits,

            // Dodge metrics from session
            TotalSkillshotsFired = session.TotalSkillshotsFired,
            SkillshotsDodged = session.SkillshotsDodged,

            // Positioning metrics (calculated)
            AverageDistanceFromThreats = state.CalculateAverageDistanceFromThreats(),
            SafeZoneTimePercentage = safeZoneTime,
            DangerZoneIncidents = session.Deaths, // Using deaths as proxy
            PositioningScore = positioningScore,

            // Damage/health metrics
            TotalDamageTaken = session.TotalDamageTaken,
            CurrentHealthPercentage = state.Hero.HealthPercentage,
            Deaths = session.Deaths,

            // Cooldown metrics
            TotalAbilitiesUsed = session.TotalAbilitiesUsed,
            AbilitiesHit = session.AbilitiesHit,
            CooldownWastePercentage = cooldownWaste
        };

        return Task.FromResult(metrics);
    }

    /// <summary>
    /// Calculate a positioning score (0-100) based on:
    /// 1. Distance from incoming skillshots (higher = safer)
    /// 2. Proximity to last-hittable or low-health minions (closer = better for farming)
    /// 3. Zone positioning (safe vs danger zone)
    /// </summary>
    private double CalculatePositioningScore(GameState state)
    {
        var score = 50.0; // Start neutral

        // Factor 1: Distance from active projectiles (+/- 30 points)
        var activeProjectiles = state.Projectiles.Where(p => p.IsActive).ToList();
        if (activeProjectiles.Any())
        {
            var avgProjectileDistance = activeProjectiles
                .Average(p => state.Hero.Position.EuclideanDistanceTo(p.GridPosition));

            // More distance = better (max +30 for >5 units away, -20 for <2 units)
            if (avgProjectileDistance > 5)
                score += 30;
            else if (avgProjectileDistance > 3)
                score += 15;
            else if (avgProjectileDistance < 2)
                score -= 20;
        }
        else
        {
            // No projectiles = +10 (not in immediate danger)
            score += 10;
        }

        // Factor 2: Proximity to last-hittable minions (+/- 20 points)
        var lastHittableMinions = state.GetLastHittableMinions().ToList();
        if (lastHittableMinions.Any())
        {
            // In range of last-hittable minion = excellent positioning
            score += 20;
        }
        else
        {
            // Check for low-health minions we should move towards
            var lowHealthMinions = state.Minions
                .Where(m => m.IsAlive && m.IsEnemy && m.HealthPercentage < 50)
                .ToList();

            if (lowHealthMinions.Any())
            {
                var closestLowHealth = lowHealthMinions
                    .Min(m => state.Hero.Position.ManhattanDistanceTo(m.Position));

                // Close to low-health minion = good positioning
                if (closestLowHealth <= state.Hero.AttackRange)
                    score += 15;
                else if (closestLowHealth <= 4)
                    score += 5;
                else
                    score -= 5; // Too far from farming opportunity
            }
        }

        // Factor 3: Safe zone bonus (+10 points)
        if (state.Hero.Position.IsInSafeZone)
        {
            score += 10;
        }

        // Factor 4: Danger zone penalty (-15 points) unless farming
        if (state.Hero.Position.IsInDangerZone && !lastHittableMinions.Any())
        {
            score -= 15;
        }

        // Factor 5: Health-based positioning (-10 if low health and in danger)
        if (state.Hero.HealthPercentage < 50 && !state.Hero.Position.IsInSafeZone)
        {
            score -= 10;
        }

        return Math.Clamp(score, 0, 100);
    }

    /// <summary>
    /// Calculate percentage of time abilities were wasted (off cooldown but not used).
    /// </summary>
    private double CalculateCooldownWaste(GameState state, TrainingSession session)
    {
        // Simplified calculation: if abilities are ready and not being used frequently
        var totalPossibleUsages = session.GameTimeSeconds / 5.0; // Assume one ability every 5 seconds max
        var actualUsages = session.TotalAbilitiesUsed;

        if (totalPossibleUsages < 1) return 0;

        var usageRate = actualUsages / totalPossibleUsages;
        var wasteRate = Math.Max(0, 1 - usageRate * 2); // Allow some slack

        return wasteRate * 100;
    }
}