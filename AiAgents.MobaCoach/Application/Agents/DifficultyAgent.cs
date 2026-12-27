using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Domain.Enums;
using AiAgents.MobaCoach.Domain.Rules;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Application.Agents;

/// <summary>
/// Dynamic difficulty adjustment: keeps the training challenging but not overwhelming.
/// </summary>
public class DifficultyAgent : IDifficultyAgent
{
    public DifficultyAdjustment EvaluateDifficulty(
        GameMetrics metrics, DifficultyLevel currentLevel, double targetRate, DifficultyHistory history, double gameTime)
    {
        var isGood = CoachingRules.IsGoodPerformance(metrics, targetRate);
        var streak = isGood ? history.GoodStreak + 1 : 0;
        var badStreak = !isGood && CoachingRules.IsStruggling(metrics, targetRate) ? history.BadStreak + 1 : 0;
        var direction = CoachingRules.ShouldAdjustDifficulty(
            metrics, currentLevel, history with { GoodStreak = streak, BadStreak = badStreak }, gameTime);
        var newLevel = CoachingRules.AdjustDifficulty(currentLevel, direction);

        return new DifficultyAdjustment
        {
            NewLevel = newLevel,
            Direction = direction,
            IsGoodPerformance = isGood,
            GoodStreak = direction == 0 ? streak : 0,
            BadStreak = direction == 0 ? badStreak : 0,
            Reason = Explain(metrics, currentLevel, newLevel, direction, targetRate, streak, history.RequiredStreak)
        };
    }

    private static string Explain(
        GameMetrics m, DifficultyLevel current, DifficultyLevel next, int direction, double target, int streak,
        int requiredStreak)
    {
        var rates = $"LH: {Rate(m.RecentLastHitPercentage, m.RecentMinions)}, " +
                    $"Dodge: {Rate(m.RecentDodgePercentage, m.RecentSkillshots)}";

        if (direction > 0) return $"{current} → {next}! {streak} good evaluations in a row. {rates}";

        if (direction < 0)
        {
            var dodgeIsWorse = m.RecentSkillshots > 0
                               && (m.RecentMinions == 0 || m.RecentDodgePercentage < m.RecentLastHitPercentage);
            return $"{current} → {next}. Struggling with {(dodgeIsWorse ? "dodging" : "last-hitting")}. {rates}";
        }

        if (!CoachingRules.HasEnoughData(m)) return $"Staying on {current}: still collecting data. {rates}";

        return streak > 0
            ? $"Staying on {current}. Good streak {streak}/{requiredStreak}. {rates}"
            : $"Staying on {current} (target {target:P0}). {rates}";
    }

    private static string Rate(double percentage, int samples) => samples == 0 ? "-" : $"{percentage:F0}%";
}
