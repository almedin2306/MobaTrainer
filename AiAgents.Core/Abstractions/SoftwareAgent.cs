using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AiAgents.Core.Abstractions;

/// <summary>
/// Base class for all software agents following the Sense → Think → Act → Learn cycle.
/// TPercept: What the agent perceives from the environment
/// TAction: What actions the agent can take
/// TResult: The result of executing one tick/step
/// TExperience: What the agent learns from (for the Learn phase)
/// </summary>
public abstract class SoftwareAgent<TPercept, TAction, TResult, TExperience>
    where TResult : class
{
    /// <summary>
    /// Unique identifier for this agent instance
    /// </summary>
    public Guid AgentId { get; } = Guid.NewGuid();

    /// <summary>
    /// Human-readable name for the agent
    /// </summary>
    public abstract string AgentName { get; }

    /// <summary>
    /// Indicates whether the agent is currently active and processing
    /// </summary>
    public bool IsActive { get; protected set; } = true;

    /// <summary>
    /// SENSE: Perceive the current state of the environment.
    /// Returns null if there's nothing to perceive (no work available).
    /// </summary>
    protected abstract Task<TPercept?> SenseAsync(CancellationToken ct);

    /// <summary>
    /// THINK: Analyze the percept and decide on an action.
    /// This is where decision logic, rules, or ML models are applied.
    /// </summary>
    protected abstract Task<TAction> ThinkAsync(TPercept percept, CancellationToken ct);

    /// <summary>
    /// ACT: Execute the decided action and produce a result.
    /// This changes the state of the world/system.
    /// </summary>
    protected abstract Task<TResult> ActAsync(TPercept percept, TAction action, CancellationToken ct);

    /// <summary>
    /// LEARN (optional): Update internal knowledge based on experience.
    /// Called after Act to allow the agent to improve over time.
    /// </summary>
    protected virtual Task LearnAsync(TExperience experience, CancellationToken ct)
    {
        // Default: no learning. Override in subclasses that learn.
        return Task.CompletedTask;
    }

    /// <summary>
    /// Execute one complete tick of the agent cycle: Sense → Think → Act → Learn.
    /// Returns null if there was no work to do (idempotent behavior).
    /// This method should be SHORT and NON-BLOCKING.
    /// </summary>
    public async Task<TResult?> StepAsync(CancellationToken ct)
    {
        if (!IsActive)
            return null;

        // SENSE: Perceive the environment
        var percept = await SenseAsync(ct);
        if (percept == null)
            return null; // No work to do - return null for idempotent behavior

        // THINK: Decide on action
        var action = await ThinkAsync(percept, ct);

        // ACT: Execute action and get result
        var result = await ActAsync(percept, action, ct);

        // LEARN: Optional learning from this experience
        var experience = CreateExperience(percept, action, result);
        if (experience != null)
        {
            await LearnAsync(experience, ct);
        }

        return result;
    }

    /// <summary>
    /// Create an experience object from the current tick for learning.
    /// Override this to provide learning data. Return null to skip learning.
    /// </summary>
    protected virtual TExperience? CreateExperience(TPercept percept, TAction action, TResult result)
    {
        return default;
    }

    /// <summary>
    /// Stop the agent gracefully
    /// </summary>
    public virtual void Stop()
    {
        IsActive = false;
    }

    /// <summary>
    /// Resume the agent
    /// </summary>
    public virtual void Resume()
    {
        IsActive = true;
    }
}