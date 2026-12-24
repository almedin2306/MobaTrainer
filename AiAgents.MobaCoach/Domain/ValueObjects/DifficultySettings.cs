namespace AiAgents.MobaCoach.Domain.ValueObjects;

/// <summary>
/// Settings that change based on difficulty level.
/// Used by the DifficultyAgent to adjust the game challenge.
/// </summary>
public record DifficultySettings
{
    /// <summary>
    /// Speed of enemy skillshots (grid cells per second)
    /// </summary>
    public double SkillshotSpeed { get; init; }

    /// <summary>
    /// Width of skillshots (in grid cells)
    /// </summary>
    public double SkillshotWidth { get; init; }

    /// <summary>
    /// Interval between skillshots (seconds)
    /// </summary>
    public double SkillshotInterval { get; init; }

    /// <summary>
    /// Minion HP (affects last-hit timing window)
    /// </summary>
    public int MinionHp { get; init; }

    /// <summary>
    /// Minion spawn interval (seconds)
    /// </summary>
    public double MinionSpawnInterval { get; init; }

    /// <summary>
    /// Number of enemy threats on the field
    /// </summary>
    public int EnemyCount { get; init; }

    /// <summary>
    /// Player hero damage per attack
    /// </summary>
    public int HeroDamage { get; init; }

    /// <summary>
    /// Time window to last-hit a minion (seconds)
    /// </summary>
    public double LastHitWindow { get; init; }

    /// <summary>
    /// Reaction time given before skillshot reaches player (seconds)
    /// </summary>
    public double ReactionTimeAllowed { get; init; }

    /// <summary>
    /// Target success rate the coach aims for (0.6-0.8 is optimal for learning)
    /// </summary>
    public double TargetSuccessRate { get; init; }

    /// <summary>
    /// Enemy spawn interval in seconds (approximate, has randomness)
    /// </summary>
    public double EnemySpawnInterval { get; init; }

    /// <summary>
    /// Multiplier for enemy attack speed (higher = faster attacks)
    /// </summary>
    public double EnemyAttackSpeedMultiplier { get; init; }

    /// <summary>
    /// Get default settings for a difficulty level
    /// </summary>
    public static DifficultySettings ForLevel(Enums.DifficultyLevel level)
    {
        return level switch
        {
            Enums.DifficultyLevel.Beginner => new DifficultySettings
            {
                SkillshotSpeed = 2.0,
                SkillshotWidth = 1.0,
                SkillshotInterval = 4.0,
                MinionHp = 100,
                MinionSpawnInterval = 5.0,
                EnemyCount = 1,
                HeroDamage = 50,
                LastHitWindow = 1.5,
                ReactionTimeAllowed = 2.0,
                TargetSuccessRate = 0.75,
                EnemySpawnInterval = 60.0,  // 1 per minute
                EnemyAttackSpeedMultiplier = 0.7  // Slower attacks
            },
            Enums.DifficultyLevel.Intermediate => new DifficultySettings
            {
                SkillshotSpeed = 3.5,
                SkillshotWidth = 1.0,
                SkillshotInterval = 3.0,
                MinionHp = 120,
                MinionSpawnInterval = 4.0,
                EnemyCount = 1,
                HeroDamage = 50,
                LastHitWindow = 1.0,
                ReactionTimeAllowed = 1.5,
                TargetSuccessRate = 0.70,
                EnemySpawnInterval = 50.0,
                EnemyAttackSpeedMultiplier = 0.85
            },
            Enums.DifficultyLevel.Advanced => new DifficultySettings
            {
                SkillshotSpeed = 5.0,
                SkillshotWidth = 1.5,
                SkillshotInterval = 2.5,
                MinionHp = 140,
                MinionSpawnInterval = 3.5,
                EnemyCount = 2,
                HeroDamage = 55,
                LastHitWindow = 0.75,
                ReactionTimeAllowed = 1.0,
                TargetSuccessRate = 0.65,
                EnemySpawnInterval = 45.0,
                EnemyAttackSpeedMultiplier = 1.0
            },
            Enums.DifficultyLevel.Expert => new DifficultySettings
            {
                SkillshotSpeed = 6.5,
                SkillshotWidth = 1.5,
                SkillshotInterval = 2.0,
                MinionHp = 160,
                MinionSpawnInterval = 3.0,
                EnemyCount = 2,
                HeroDamage = 55,
                LastHitWindow = 0.5,
                ReactionTimeAllowed = 0.75,
                TargetSuccessRate = 0.60,
                EnemySpawnInterval = 40.0,
                EnemyAttackSpeedMultiplier = 1.2
            },
            Enums.DifficultyLevel.Master => new DifficultySettings
            {
                SkillshotSpeed = 8.0,
                SkillshotWidth = 2.0,
                SkillshotInterval = 1.5,
                MinionHp = 180,
                MinionSpawnInterval = 2.5,
                EnemyCount = 3,
                HeroDamage = 60,
                LastHitWindow = 0.35,
                ReactionTimeAllowed = 0.5,
                TargetSuccessRate = 0.55,
                EnemySpawnInterval = 35.0,
                EnemyAttackSpeedMultiplier = 1.4
            },
            _ => ForLevel(Enums.DifficultyLevel.Beginner)
        };
    }
}