using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Rules;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Application.Agents;

/// <summary>
/// ACT phase agent: Provides real-time coaching advice.
/// Generates immediate, actionable tips based on current game state.
/// Only recommends abilities when they are available.
/// Learns from advice effectiveness to prioritize successful advice.
/// </summary>
public class CoachingAgent : ICoachingAgent
{
    private DateTime _lastAdviceTime = DateTime.MinValue;
    private string _lastAdvice = string.Empty;

    /// <summary>
    /// Minimum time between advice (avoid spamming)
    /// </summary>
    private static readonly TimeSpan AdviceCooldown = TimeSpan.FromSeconds(1.5);

    /// <summary>
    /// Provide real-time advice based on current state.
    /// Returns null if no advice is needed or if on cooldown.
    /// Uses effectiveness tracking to prioritize successful advice.
    /// </summary>
    public CoachAdviceResult? ProvideAdvice(GameMetrics metrics, GameState state, TrainingSession? session = null)
    {
        // Check cooldown to avoid spamming advice (but allow urgent advice)
        var timeSinceLastAdvice = DateTime.UtcNow - _lastAdviceTime;

        // Use domain rules to generate advice
        var adviceResult = CoachingRules.GenerateAdvice(metrics, state);

        if (adviceResult == null)
        {
            return null;
        }

        var (advice, reason, priority, adviceKey, targetMetric) = adviceResult.Value;

        // Apply effectiveness boost/penalty if we have tracking data
        if (session != null && !string.IsNullOrEmpty(adviceKey) &&
            session.AdviceEffectivenessTracker.TryGetValue(adviceKey, out var effectiveness))
        {
            // Boost priority for effective advice, lower for ineffective
            if (effectiveness.TimesGiven >= 3)
            {
                if (effectiveness.EffectivenessRate > 0.6)
                {
                    // This advice works well, keep giving it
                    priority = priority == CoachingRules.AdvicePriority.Medium
                        ? CoachingRules.AdvicePriority.High
                        : priority;
                }
                else if (effectiveness.EffectivenessRate < 0.3)
                {
                    // This advice doesn't work, lower priority
                    priority = priority == CoachingRules.AdvicePriority.High
                        ? CoachingRules.AdvicePriority.Medium
                        : priority;
                }
            }
        }

        // Allow urgent advice through faster
        var requiredCooldown = priority == CoachingRules.AdvicePriority.Urgent
            ? TimeSpan.FromSeconds(0.5)
            : AdviceCooldown;

        if (timeSinceLastAdvice < requiredCooldown)
        {
            return null;
        }

        // Avoid repeating the same advice (unless urgent)
        if (advice == _lastAdvice && priority != CoachingRules.AdvicePriority.Urgent
            && timeSinceLastAdvice < TimeSpan.FromSeconds(8))
        {
            return null;
        }

        // Update tracking
        _lastAdviceTime = DateTime.UtcNow;
        _lastAdvice = advice;

        // Map domain priority to interface priority
        var interfacePriority = priority switch
        {
            CoachingRules.AdvicePriority.Urgent => AdvicePriority.Urgent,
            CoachingRules.AdvicePriority.High => AdvicePriority.High,
            CoachingRules.AdvicePriority.Medium => AdvicePriority.Normal,
            _ => AdvicePriority.Low
        };

        return new CoachAdviceResult
        {
            Advice = advice,
            Reason = reason,
            Priority = interfacePriority,
            Timestamp = DateTime.UtcNow,
            AdviceKey = adviceKey,
            TargetMetric = targetMetric
        };
    }
}