using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AiAgents.Core.Models;

/// <summary>
/// Represents the current state of an agent for monitoring/persistence.
/// </summary>
public class AgentState
{
    /// <summary>
    /// The agent's unique identifier
    /// </summary>
    public Guid AgentId { get; init; }

    /// <summary>
    /// The agent's name
    /// </summary>
    public string AgentName { get; init; } = string.Empty;

    /// <summary>
    /// Whether the agent is currently active
    /// </summary>
    public bool IsActive { get; set; }

    /// <summary>
    /// Total number of ticks executed
    /// </summary>
    public long TotalTicks { get; set; }

    /// <summary>
    /// Number of ticks that had work to do
    /// </summary>
    public long WorkTicks { get; set; }

    /// <summary>
    /// When the agent was started
    /// </summary>
    public DateTime StartedAt { get; init; } = DateTime.UtcNow;

    /// <summary>
    /// When the last tick was executed
    /// </summary>
    public DateTime? LastTickAt { get; set; }

    /// <summary>
    /// Average tick duration in milliseconds
    /// </summary>
    public double AverageTickDurationMs { get; set; }

    /// <summary>
    /// Number of errors encountered
    /// </summary>
    public int ErrorCount { get; set; }

    /// <summary>
    /// Last error message, if any
    /// </summary>
    public string? LastError { get; set; }
}