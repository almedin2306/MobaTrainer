using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AiAgents.MobaCoach.Domain.Enums;

/// <summary>
/// Status of a training session.
/// </summary>
public enum SessionStatus
{
    /// <summary>
    /// Session is being set up
    /// </summary>
    Initializing = 0,

    /// <summary>
    /// Session is actively running
    /// </summary>
    Active = 1,

    /// <summary>
    /// Session is temporarily paused
    /// </summary>
    Paused = 2,

    /// <summary>
    /// Session completed successfully
    /// </summary>
    Completed = 3,

    /// <summary>
    /// Session was cancelled by user
    /// </summary>
    Cancelled = 4,

    /// <summary>
    /// Session ended due to an error
    /// </summary>
    Error = 5
}

/// <summary>
/// Player action types for input handling.
/// </summary>
public enum PlayerActionType
{
    /// <summary>
    /// Move to a position on the grid
    /// </summary>
    Move = 0,

    /// <summary>
    /// Attack a target (minion or enemy)
    /// </summary>
    Attack = 1,

    /// <summary>
    /// Use ability 1
    /// </summary>
    Ability1 = 2,

    /// <summary>
    /// Use ability 2
    /// </summary>
    Ability2 = 3,

    /// <summary>
    /// Do nothing this tick
    /// </summary>
    Idle = 4
}
