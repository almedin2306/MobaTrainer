namespace AiAgents.MobaCoach.Domain.Enums;

/// <summary>
/// Difficulty levels for training drills.
/// The coach agent adjusts difficulty based on player performance.
/// </summary>
public enum DifficultyLevel
{
    /// <summary>
    /// Easiest level - slow projectiles, more time to react
    /// </summary>
    Beginner = 1,

    /// <summary>
    /// Moderate difficulty - normal speeds
    /// </summary>
    Intermediate = 2,

    /// <summary>
    /// Challenging - faster projectiles, more enemies
    /// </summary>
    Advanced = 3,

    /// <summary>
    /// Very hard - near-professional level challenges
    /// </summary>
    Expert = 4,

    /// <summary>
    /// Maximum difficulty - for testing limits
    /// </summary>
    Master = 5
}