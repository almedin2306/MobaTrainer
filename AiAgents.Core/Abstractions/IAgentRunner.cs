using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AiAgents.Core.Abstractions;

/// <summary>
/// Interface for agent runners that orchestrate the agent lifecycle.
/// The runner is responsible for calling StepAsync in a loop.
/// </summary>
/// <typeparam name="TResult">The type of result produced by each tick</typeparam>
public interface IAgentRunner<TResult> where TResult : class
{
    /// <summary>
    /// Execute a single step/tick of the agent.
    /// Returns null if there was no work to do.
    /// This method should be SHORT, NON-BLOCKING, and IDEMPOTENT.
    /// </summary>
    Task<TResult?> StepAsync(CancellationToken ct);

    /// <summary>
    /// Check if the runner has work available.
    /// </summary>
    Task<bool> HasWorkAsync(CancellationToken ct);

    /// <summary>
    /// Stop the runner gracefully.
    /// </summary>
    void Stop();

    /// <summary>
    /// Resume the runner.
    /// </summary>
    void Resume();

    /// <summary>
    /// Indicates whether the runner is currently active.
    /// </summary>
    bool IsActive { get; }
}

/// <summary>
/// Event arguments for tick completion events.
/// </summary>
/// <typeparam name="TResult">The type of result from the tick</typeparam>
public class TickCompletedEventArgs<TResult> : EventArgs where TResult : class
{
    public TResult? Result { get; init; }
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;
    public TimeSpan Duration { get; init; }
    public bool HadWork => Result != null;
}

/// <summary>
/// Extended runner interface that provides events for monitoring.
/// </summary>
/// <typeparam name="TResult">The type of result produced by each tick</typeparam>
public interface IObservableAgentRunner<TResult> : IAgentRunner<TResult> where TResult : class
{
    /// <summary>
    /// Event fired after each tick completes.
    /// </summary>
    event EventHandler<TickCompletedEventArgs<TResult>>? TickCompleted;

    /// <summary>
    /// Event fired when an error occurs during a tick.
    /// </summary>
    event EventHandler<Exception>? TickError;
}
