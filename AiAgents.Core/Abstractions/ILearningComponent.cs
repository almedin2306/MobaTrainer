using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AiAgents.Core.Abstractions;

/// <summary>
/// Interface for learning components used in the LEARN phase.
/// A learning component updates the agent's knowledge based on experiences.
/// </summary>
/// <typeparam name="TExperience">The type of experience the agent learns from</typeparam>
public interface ILearningComponent<TExperience>
{
    /// <summary>
    /// Process a new experience and update internal knowledge.
    /// </summary>
    Task LearnFromExperienceAsync(TExperience experience, CancellationToken ct);

    /// <summary>
    /// Get the total number of experiences processed.
    /// </summary>
    int ExperienceCount { get; }

    /// <summary>
    /// Check if the component has enough data to provide reliable learning.
    /// </summary>
    bool HasSufficientData { get; }
}

/// <summary>
/// Extended learning component that can persist and restore its learned state.
/// </summary>
/// <typeparam name="TExperience">The type of experience the agent learns from</typeparam>
public interface IPersistentLearningComponent<TExperience> : ILearningComponent<TExperience>
{
    /// <summary>
    /// Save the current learned state to storage.
    /// </summary>
    Task SaveStateAsync(CancellationToken ct);

    /// <summary>
    /// Load previously saved learned state from storage.
    /// </summary>
    Task LoadStateAsync(CancellationToken ct);

    /// <summary>
    /// Reset all learned knowledge to initial state.
    /// </summary>
    Task ResetAsync(CancellationToken ct);
}