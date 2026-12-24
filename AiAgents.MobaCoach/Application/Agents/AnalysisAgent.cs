using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Application.Agents;

/// <summary>
/// SENSE: turns the raw game state into metrics that mean something to a coach.
/// </summary>
public class AnalysisAgent : IAnalysisAgent
{
    // Weight of the newest sample; at two samples per second this averages over roughly 5 seconds
    private const double PositioningSmoothing = 0.1;

    public GameMetrics CollectMetrics(GameState state, TrainingSession session)
    {
        state.SmoothedPositioning +=
            PositioningSmoothing * (CalculatePositioningScore(state) - state.SmoothedPositioning);

        return new GameMetrics
        {
            SessionId = session.Id,
            GameTimeSeconds = session.GameTimeSeconds,

            TotalMinionDeaths = session.TotalMinionDeaths,
            SuccessfulLastHits = session.SuccessfulLastHits,
            TotalSkillshotsFired = session.TotalSkillshotsFired,
            SkillshotsDodged = session.SkillshotsDodged,

            RecentMinions = state.RecentLastHits.Count,
            RecentLastHitPercentage = state.RecentLastHits.Percentage,
            RecentSkillshots = state.RecentDodges.Count,
            RecentDodgePercentage = state.RecentDodges.Percentage,

            AverageDistanceFromThreats = state.CalculateAverageDistanceFromThreats(),
            SafeZoneTimePercentage = state.TotalTicks > 0 ? state.SafeZoneTicks * 100.0 / state.TotalTicks : 0,
            DangerZoneIncidents = state.DangerZoneEntries,
            PositioningScore = state.SmoothedPositioning,

            TotalDamageTaken = session.TotalDamageTaken,
            CurrentHealthPercentage = state.Hero.HealthPercentage,
            Deaths = session.Deaths,

            TotalAbilitiesUsed = session.TotalAbilitiesUsed,
            AbilitiesHit = session.AbilitiesHit,
            CooldownWastePercentage = CalculateCooldownWaste(state, session)
        };
    }

    /// <summary>
    /// How good the current position is, 0-100
    /// </summary>
    private static double CalculatePositioningScore(GameState state)
    {
        var hero = state.Hero;
        var score = 50.0;

        // Distance from active projectiles
        if (state.Projectiles.Count == 0)
        {
            score += 10;
        }
        else
        {
            score += state.CalculateAverageDistanceFromThreats() switch
            {
                > 5 => 30,
                > 3 => 15,
                < 2 => -20,
                _ => 0
            };
        }

        // Closeness to minions that are, or soon will be, worth hitting
        var canFarm = state.GetLastHittableMinions().Any();
        if (canFarm)
        {
            score += 20;
        }
        else
        {
            var lowHealth = state.Minions.Where(m => m.IsAlive && m.HealthPercentage < 50).ToList();
            if (lowHealth.Count > 0)
            {
                var closest = lowHealth.Min(m => hero.Position.ManhattanDistanceTo(m.Position));
                score += closest <= hero.AttackRange ? 15 : closest <= 4 ? 5 : -5;
            }
        }

        if (hero.Position.IsInSafeZone) score += 10;
        if (hero.Position.IsInDangerZone && !canFarm) score -= 15;
        if (hero.HealthPercentage < 50 && !hero.Position.IsInSafeZone) score -= 10;

        return Math.Clamp(score, 0, 100);
    }

    /// <summary>
    /// Share of possible ability uses that were not taken
    /// </summary>
    private static double CalculateCooldownWaste(GameState state, TrainingSession session)
    {
        var possible = session.GameTimeSeconds / state.Hero.Ability1Cooldown
                       + session.GameTimeSeconds / state.Hero.Ability2Cooldown;
        return possible < 1 ? 0 : Math.Clamp(1 - session.TotalAbilitiesUsed / possible, 0, 1) * 100;
    }
}
