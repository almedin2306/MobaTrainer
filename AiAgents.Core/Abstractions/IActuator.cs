using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AiAgents.Core.Abstractions;

/// <summary>
/// Interface for actuators that execute actions in the ACT phase.
/// An actuator takes a decided action and applies it to the environment.
/// </summary>
/// <typeparam name="TAction">The action to execute</typeparam>
/// <typeparam name="TResult">The result of executing the action</typeparam>
public interface IActuator<TAction, TResult>
{
    /// <summary>
    /// Execute the given action and return the result.
    /// This is where the agent actually changes the state of the world.
    /// </summary>
    Task<TResult> ExecuteAsync(TAction action, CancellationToken ct);

    /// <summary>
    /// Check if the actuator is ready to execute actions.
    /// Returns false if the actuator is busy or unavailable.
    /// </summary>
    bool IsReady { get; }
}

/// <summary>
/// Extended actuator that can validate actions before execution.
/// </summary>
/// <typeparam name="TAction">The action to execute</typeparam>
/// <typeparam name="TResult">The result of executing the action</typeparam>
public interface IValidatingActuator<TAction, TResult> : IActuator<TAction, TResult>
{
    /// <summary>
    /// Validate whether the action can be executed in the current state.
    /// </summary>
    Task<bool> CanExecuteAsync(TAction action, CancellationToken ct);

    /// <summary>
    /// Get the reason why the last action validation failed, if any.
    /// </summary>
    string? GetLastValidationError();
}
