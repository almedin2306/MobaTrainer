using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AiAgents.Core.Abstractions;

/// <summary>
/// Interface for components that provide perception data to agents.
/// The SENSE phase uses this to read the current state of the environment.
/// </summary>
/// <typeparam name="TPercept">The type of data perceived from the environment</typeparam>
public interface IPerceptionSource<TPercept>
{
    /// <summary>
    /// Get the current perception from the environment.
    /// Returns null if there's nothing to perceive.
    /// </summary>
    Task<TPercept?> GetPerceptAsync(CancellationToken ct);

    /// <summary>
    /// Check if there's any perception data available without consuming it.
    /// Useful for checking if there's work to do before committing to a tick.
    /// </summary>
    Task<bool> HasPerceptAvailableAsync(CancellationToken ct);
}