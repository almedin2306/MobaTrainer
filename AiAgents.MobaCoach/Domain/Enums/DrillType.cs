namespace AiAgents.MobaCoach.Domain.Enums;

/// <summary>
/// Types of training drills available in the MOBA training platform.
/// Each drill focuses on a specific micro-skill.
/// </summary>
public enum DrillType
{
    /// <summary>
    /// No specific drill - free play mode
    /// </summary>
    None = 0,

    /// <summary>
    /// Practice last-hitting minions (timing attacks to kill minions at low HP)
    /// </summary>
    LastHit = 1,

    /// <summary>
    /// Practice dodging enemy skillshots (projectiles)
    /// </summary>
    DodgeSkillshot = 2,

    /// <summary>
    /// Practice maintaining safe positioning relative to threats
    /// </summary>
    Positioning = 3,

    /// <summary>
    /// Practice last-hitting while under pressure (with enemy harass)
    /// </summary>
    LastHitUnderPressure = 4,

    /// <summary>
    /// Practice using abilities on cooldown efficiently
    /// </summary>
    CooldownManagement = 5,

    /// <summary>
    /// Combined drill testing multiple skills
    /// </summary>
    Combined = 6
}