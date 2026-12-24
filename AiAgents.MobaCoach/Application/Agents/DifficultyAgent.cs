using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Domain.Enums;
using AiAgents.MobaCoach.Domain.Rules;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Application.Agents;

/// <summary>
/// THINK phase agent: Evaluates and adjusts difficulty level.
/// Implements Dynamic Difficulty Adjustment (DDA) to keep player in optimal learning zone.
/// </summary>
public class DifficultyAgent : IDifficultyAgent
{
    /// <summary>
    /// Evaluate current performance and decide if difficulty should change.
    /// Goal: Keep player's success rate near the target (typically 60-70% for optimal learning).
    /// </summary>
    public DifficultyAdjustment EvaluateDifficulty(
        GameMetrics metrics,
        DifficultyLevel currentLevel,
        DifficultySettings settings,
        int consecutiveGoodEvaluations = 0,
        double gameTime = 0)
    {
        // Calculate the adjustment direction using domain rules
        var direction = CoachingRules.ShouldAdjustDifficulty(
            metrics,
            currentLevel,
            settings.TargetSuccessRate,
            consecutiveGoodEvaluations,
            gameTime);

        // Determine new level
        var newLevel = CoachingRules.AdjustDifficulty(currentLevel, direction);

        // Check if this was a good evaluation (for tracking)
        var isGoodPerformance = CoachingRules.IsGoodPerformance(metrics, settings.TargetSuccessRate);

        // Generate reason
        var reason = GenerateReason(metrics, currentLevel, newLevel, direction, settings.TargetSuccessRate, consecutiveGoodEvaluations);

        return new DifficultyAdjustment
        {
            NewLevel = newLevel,
            Direction = direction,
            Reason = reason,
            IsGoodPerformance = isGoodPerformance
        };
    }

    /// <summary>
    /// Generate human-readable reason for the adjustment.
    /// </summary>
    private string GenerateReason(
        GameMetrics metrics,
        DifficultyLevel current,
        DifficultyLevel newLevel,
        int direction,
        double targetRate,
        int consecutiveGood)
    {
        var currentSuccessRate = CalculateSuccessRate(metrics);
        var lastHitPct = metrics.LastHitPercentage;
        var dodgePct = metrics.DodgePercentage;

        if (direction == 0)
        {
            if (consecutiveGood > 0)
            {
                return $"Difficulty: {current}. Good streak: {consecutiveGood}/{CoachingRules.ConsecutiveGoodEvaluationsForIncrease}. " +
                       $"LH: {lastHitPct:F0}%, Dodge: {dodgePct:F0}%";
            }
            return $"Difficulty: {current}. LH: {lastHitPct:F0}%, Dodge: {dodgePct:F0}% (target: {targetRate:P0})";
        }

        if (direction < 0)
        {
            var weakness = lastHitPct < dodgePct ? "last-hitting" : "dodging";
            return $"⬇️ {current} → {newLevel}. Struggling with {weakness}. " +
                   $"LH: {lastHitPct:F0}%, Dodge: {dodgePct:F0}%";
        }

        return $"⬆️ {current} → {newLevel}! Excellent performance! " +
               $"LH: {lastHitPct:F0}%, Dodge: {dodgePct:F0}%";
    }

    /// <summary>
    /// Calculate overall success rate from metrics.
    /// </summary>
    private double CalculateSuccessRate(GameMetrics metrics)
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
}