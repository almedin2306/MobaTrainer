using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AiAgents.Core.DTOs;

/// <summary>
/// Base class for tick results produced by agent runners.
/// Contains common properties that all tick results should have.
/// </summary>
public abstract class TickResultBase
{
    /// <summary>
    /// Unique identifier for this tick
    /// </summary>
    public Guid TickId { get; init; } = Guid.NewGuid();

    /// <summary>
    /// When this tick was executed
    /// </summary>
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;

    /// <summary>
    /// How long the tick took to execute
    /// </summary>
    public TimeSpan Duration { get; init; }

    /// <summary>
    /// Indicates whether any work was done in this tick
    /// </summary>
    public bool HadWork { get; init; } = true;

    /// <summary>
    /// Optional message describing what happened in this tick
    /// </summary>
    public string? Message { get; init; }

    /// <summary>
    /// The phase that was active during this tick (for logging/debugging)
    /// </summary>
    public AgentPhase Phase { get; init; } = AgentPhase.Complete;
}

/// <summary>
/// Enumeration of agent phases for tracking/logging
/// </summary>
public enum AgentPhase
{
    Idle,
    Sense,
    Think,
    Act,
    Learn,
    Complete,
    Error
}
