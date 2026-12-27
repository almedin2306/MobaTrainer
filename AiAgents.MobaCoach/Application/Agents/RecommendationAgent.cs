using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Domain.Enums;
using AiAgents.MobaCoach.Domain.Rules;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Application.Agents;

/// <summary>
/// Recommends which drill to practise next, and explains why.
/// </summary>
public class RecommendationAgent : IRecommendationAgent
{
    public DrillRecommendation RecommendDrill(
        GameMetrics metrics, DrillType currentDrill, int iterationsWithoutImprovement, double timeInDrill)
    {
        var recommended = CoachingRules.SelectDrill(metrics, currentDrill, iterationsWithoutImprovement, timeInDrill);

        return new DrillRecommendation
        {
            RecommendedDrill = recommended,
            IsChange = recommended != currentDrill,
            Reason = Explain(metrics, recommended, currentDrill, iterationsWithoutImprovement),
            Confidence = CalculateConfidence(metrics)
        };
    }

    private static string Explain(GameMetrics m, DrillType recommended, DrillType current, int stagnation)
    {
        if (recommended == current) return $"Continuing {current} - keep practising!";

        if (stagnation >= CoachingRules.MaxIterationsWithoutImprovement)
        {
            return $"No improvement in {current} after {stagnation} evaluations. Trying {recommended} instead.";
        }

        return recommended switch
        {
            DrillType.DodgeSkillshot =>
                $"Dodge rate is {m.RecentDodgePercentage:F0}% (below {CoachingRules.DodgeAcceptableThreshold}%). Focusing on dodging.",
            DrillType.LastHit =>
                $"Last-hit rate is {m.RecentLastHitPercentage:F0}% (below {CoachingRules.LastHitAcceptableThreshold}%). Focusing on last-hitting.",
            DrillType.Positioning =>
                $"Positioning score is {m.PositioningScore:F0} (below {CoachingRules.PositioningAcceptableThreshold}). Focusing on positioning.",
            DrillType.LastHitUnderPressure => "The basics are solid. Last-hitting while dodging is next.",
            DrillType.Combined => "Last-hitting and dodging are both on target. Time for everything at once.",
            _ => $"Switching to {recommended}."
        };
    }

    /// <summary>
    /// More evidence, more confidence (30%-100%)
    /// </summary>
    private static double CalculateConfidence(GameMetrics m)
    {
        var evidence = new[]
        {
            m.RecentMinions >= CoachingRules.MinSamples,
            m.RecentSkillshots >= CoachingRules.MinSamples,
            m.GameTimeSeconds >= 30
        };
        return Math.Max(0.3, evidence.Count(e => e) / 3.0);
    }
}
