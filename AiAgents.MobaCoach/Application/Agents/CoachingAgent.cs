using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Application.Learning;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Rules;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Application.Agents;

/// <summary>
/// Chooses what to say. Rules propose candidates; the choice between them is utility-based:
/// utility = priority + how well this advice has worked for this player before.
/// </summary>
public class CoachingAgent : ICoachingAgent
{
    // All times are game seconds, so pausing the game also pauses the coach
    private const double AdviceCooldown = 5.0;
    private const double UrgentCooldown = 1.0;
    private const double RepeatCooldown = 8.0;

    // Large enough for experience to outrank one priority level, never two
    private const double LearningWeight = 3.0;
    private const double UrgentBonus = 100.0;

    private readonly IDodgePolicy _dodgePolicy;
    private readonly Dictionary<string, double> _lastGiven = new();
    private double _lastAdviceTime = double.NegativeInfinity;

    public CoachingAgent(IDodgePolicy dodgePolicy) => _dodgePolicy = dodgePolicy;

    public CoachAdviceResult? ProvideAdvice(GameMetrics metrics, GameState state, AdviceLearner learner)
    {
        var candidates = CoachingRules.GetAdviceCandidates(metrics, state, DodgeAdvisor.Advise(state, _dodgePolicy));

        var best = candidates
            .Where(c => !IsOnCooldown(c, state.GameTime, learner))
            .Select(c => (Advice: c, Utility: Utility(c, learner)))
            .OrderByDescending(c => c.Utility) // Stable sort: equal utility keeps the order of the rules
            .FirstOrDefault();

        if (best.Advice == null) return null;

        _lastAdviceTime = state.GameTime;
        _lastGiven[best.Advice.Key] = state.GameTime;

        return new CoachAdviceResult
        {
            Advice = best.Advice.Text,
            Reason = best.Advice.Reason,
            Priority = best.Advice.Priority,
            AdviceKey = best.Advice.Key,
            Target = best.Advice.Target,
            Utility = best.Utility,
            LearnedEffectiveness = learner.GetEffectiveness(best.Advice.Key)
        };
    }

    private static double Utility(AdviceCandidate c, AdviceLearner learner) =>
        (c.Priority == AdvicePriority.Urgent ? UrgentBonus : (int)c.Priority)
        + LearningWeight * (learner.GetEffectiveness(c.Key) - 0.5);

    private bool IsOnCooldown(AdviceCandidate c, double now, AdviceLearner learner)
    {
        // Danger does not wait for the normal cooldown
        if (c.Priority == AdvicePriority.Urgent) return now - _lastAdviceTime < UrgentCooldown;
        if (now - _lastAdviceTime < AdviceCooldown) return true;

        return _lastGiven.TryGetValue(c.Key, out var last)
               && now - last < RepeatCooldown * learner.GetRepeatMultiplier(c.Key);
    }
}
