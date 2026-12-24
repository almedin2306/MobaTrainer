using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Domain.Enums;
using AiAgents.MobaCoach.Domain.Rules;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Application.Agents;

/// <summary>
/// THINK phase agent: Recommends training drills based on metrics.
/// Uses CoachingRules to determine the best drill for the player's weaknesses.
/// </summary>
public class RecommendationAgent : IRecommendationAgent
{
    /// <summary>
    /// Recommend a drill based on current metrics.
    /// Implements adaptive behavior: changes drill if no improvement after iterations.
    /// </summary>
    public DrillRecommendation RecommendDrill(GameMetrics metrics, DrillType currentDrill, int iterationsWithoutImprovement)
    {
        // Use domain rules to select the drill
        var recommendedDrill = CoachingRules.SelectDrill(metrics, currentDrill, iterationsWithoutImprovement);

        // Determine reason based on metrics
        var reason = GenerateReason(metrics, recommendedDrill, currentDrill, iterationsWithoutImprovement);

        // Calculate confidence based on data quality
        var confidence = CalculateConfidence(metrics);

        return new DrillRecommendation
        {
            RecommendedDrill = recommendedDrill,
            Reason = reason,
            IsChange = recommendedDrill != currentDrill,
            Confidence = confidence
        };
    }

    /// <summary>
    /// Generate human-readable reason for the recommendation.
    /// </summary>
    private string GenerateReason(GameMetrics metrics, DrillType recommended, DrillType current, int noImprovementCount)
    {
        // If changing due to lack of improvement
        if (noImprovementCount >= CoachingRules.MaxIterationsWithoutImprovement && recommended != current)
        {
            return $"Switching from {current} drill - no improvement after {noImprovementCount} iterations. Trying {recommended} instead.";
        }

        // Explain based on metrics
        return recommended switch
        {
            DrillType.DodgeSkillshot when metrics.DodgePercentage < CoachingRules.DodgeAcceptableThreshold =>
                $"Dodge percentage is {metrics.DodgePercentage:F1}% (below {CoachingRules.DodgeAcceptableThreshold}%). Focusing on dodge training.",

            DrillType.LastHit when metrics.LastHitPercentage < CoachingRules.LastHitAcceptableThreshold =>
                $"Last-hit percentage is {metrics.LastHitPercentage:F1}% (below {CoachingRules.LastHitAcceptableThreshold}%). Focusing on last-hitting.",

            DrillType.Positioning when metrics.PositioningScore < CoachingRules.PositioningAcceptableThreshold =>
                $"Positioning score is {metrics.PositioningScore:F1} (below {CoachingRules.PositioningAcceptableThreshold}). Focusing on positioning.",

            DrillType.LastHitUnderPressure =>
                "Basic skills are solid. Advancing to last-hitting under pressure.",

            DrillType.Combined =>
                "All individual skills are acceptable. Moving to combined drill.",

            _ when recommended == current =>
                $"Continuing {current} drill - keep practicing!",

            _ => $"Switching to {recommended} drill for variety."
        };
    }

    /// <summary>
    /// Calculate confidence in the recommendation (0-1).
    /// Lower confidence when data is sparse.
    /// </summary>
    private double CalculateConfidence(GameMetrics metrics)
    {
        var dataPoints = 0;
        var maxDataPoints = 3;

        // More data = higher confidence
        if (metrics.TotalMinionDeaths >= 5) dataPoints++;
        if (metrics.TotalSkillshotsFired >= 5) dataPoints++;
        if (metrics.GameTimeSeconds >= 30) dataPoints++;

        var baseConfidence = (double)dataPoints / maxDataPoints;

        // Minimum confidence of 0.3 (still make recommendations with limited data)
        return Math.Max(0.3, baseConfidence);
    }
}