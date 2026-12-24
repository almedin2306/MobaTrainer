using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AiAgents.Core.Abstractions;

/// <summary>
/// Interface for decision-making policies used in the THINK phase.
/// A policy maps perceptions to actions based on rules, heuristics, or learned models.
/// </summary>
/// <typeparam name="TPercept">The input perception type</typeparam>
/// <typeparam name="TAction">The output action type</typeparam>
public interface IPolicy<TPercept, TAction>
{
    /// <summary>
    /// Decide on an action based on the current perception.
    /// </summary>
    Task<TAction> DecideAsync(TPercept percept, CancellationToken ct);

    /// <summary>
    /// Get the confidence level of the last decision (0.0 to 1.0).
    /// Useful for identifying "uncertain" cases that may need human review.
    /// </summary>
    double GetLastDecisionConfidence();
}

/// <summary>
/// Extended policy interface that supports adaptive behavior.
/// Used when the policy can adjust itself based on performance metrics.
/// </summary>
/// <typeparam name="TPercept">The input perception type</typeparam>
/// <typeparam name="TAction">The output action type</typeparam>
/// <typeparam name="TFeedback">The feedback type used to adjust the policy</typeparam>
public interface IAdaptivePolicy<TPercept, TAction, TFeedback> : IPolicy<TPercept, TAction>
{
    /// <summary>
    /// Adjust the policy based on feedback (e.g., performance didn't improve).
    /// </summary>
    Task AdjustAsync(TFeedback feedback, CancellationToken ct);

    /// <summary>
    /// Reset the policy to its initial state.
    /// </summary>
    void Reset();
}
