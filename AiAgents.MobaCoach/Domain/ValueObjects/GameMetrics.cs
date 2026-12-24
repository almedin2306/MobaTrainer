namespace AiAgents.MobaCoach.Domain.ValueObjects;

/// <summary>
/// Represents the current performance metrics collected during gameplay.
/// This is the primary "percept" for the coach agent's SENSE phase.
/// </summary>
public record GameMetrics
{
    /// <summary>
    /// Session this metrics snapshot belongs to
    /// </summary>
    public Guid SessionId { get; init; }

    /// <summary>
    /// When these metrics were collected
    /// </summary>
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;

    /// <summary>
    /// Game time elapsed in seconds
    /// </summary>
    public double GameTimeSeconds { get; init; }

    // ========== LAST-HIT METRICS ==========

    /// <summary>
    /// Total minions that have died (potential CS)
    /// </summary>
    public int TotalMinionDeaths { get; init; }

    /// <summary>
    /// Minions successfully last-hit by the player
    /// </summary>
    public int SuccessfulLastHits { get; init; }

    /// <summary>
    /// Last-hit percentage (0-100)
    /// </summary>
    public double LastHitPercentage => TotalMinionDeaths > 0
        ? (SuccessfulLastHits * 100.0 / TotalMinionDeaths)
        : 0;

    /// <summary>
    /// Creep Score per minute (CS/min)
    /// </summary>
    public double CsPerMinute => GameTimeSeconds > 0
        ? (SuccessfulLastHits * 60.0 / GameTimeSeconds)
        : 0;

    // ========== DODGE METRICS ==========

    /// <summary>
    /// Total skillshots fired at the player
    /// </summary>
    public int TotalSkillshotsFired { get; init; }

    /// <summary>
    /// Skillshots successfully dodged
    /// </summary>
    public int SkillshotsDodged { get; init; }

    /// <summary>
    /// Skillshots that hit the player
    /// </summary>
    public int SkillshotsHit => TotalSkillshotsFired - SkillshotsDodged;

    /// <summary>
    /// Dodge percentage (0-100)
    /// </summary>
    public double DodgePercentage => TotalSkillshotsFired > 0
        ? (SkillshotsDodged * 100.0 / TotalSkillshotsFired)
        : 100;

    // ========== RECENT FORM (rolling window, drives all coaching decisions) ==========

    public int RecentMinions { get; init; }

    /// <summary>
    /// Last-hit rate over the most recent minions (0 when there is no data yet)
    /// </summary>
    public double RecentLastHitPercentage { get; init; }

    public int RecentSkillshots { get; init; }

    /// <summary>
    /// Dodge rate over the most recent skillshots (0 when there is no data yet)
    /// </summary>
    public double RecentDodgePercentage { get; init; }

    // ========== POSITIONING METRICS ==========

    /// <summary>
    /// Average distance from threats (higher = safer)
    /// </summary>
    public double AverageDistanceFromThreats { get; init; }

    /// <summary>
    /// Percentage of time spent in safe zone
    /// </summary>
    public double SafeZoneTimePercentage { get; init; }

    /// <summary>
    /// Number of times player was caught in danger zone
    /// </summary>
    public int DangerZoneIncidents { get; init; }

    /// <summary>
    /// Positioning score (0-100, calculated from multiple factors)
    /// </summary>
    public double PositioningScore { get; init; }

    // ========== DAMAGE/HEALTH METRICS ==========

    /// <summary>
    /// Total damage taken this session
    /// </summary>
    public int TotalDamageTaken { get; init; }

    /// <summary>
    /// Damage taken per minute
    /// </summary>
    public double DamagePerMinute => GameTimeSeconds > 0
        ? (TotalDamageTaken * 60.0 / GameTimeSeconds)
        : 0;

    /// <summary>
    /// Current health percentage
    /// </summary>
    public double CurrentHealthPercentage { get; init; }

    /// <summary>
    /// Number of deaths
    /// </summary>
    public int Deaths { get; init; }

    // ========== COOLDOWN METRICS ==========

    /// <summary>
    /// Total abilities used
    /// </summary>
    public int TotalAbilitiesUsed { get; init; }

    /// <summary>
    /// Abilities that hit a target
    /// </summary>
    public int AbilitiesHit { get; init; }

    /// <summary>
    /// Ability accuracy percentage
    /// </summary>
    public double AbilityAccuracy => TotalAbilitiesUsed > 0
        ? (AbilitiesHit * 100.0 / TotalAbilitiesUsed)
        : 0;

    /// <summary>
    /// Percentage of time abilities were off cooldown but not used (wasted potential)
    /// </summary>
    public double CooldownWastePercentage { get; init; }

    // ========== COMPOSITE SCORES ==========

    /// <summary>
    /// Overall performance score (0-100)
    /// Weighted combination of all metrics
    /// </summary>
    public double OverallScore => CalculateOverallScore();

    private double CalculateOverallScore()
    {
        // Weights for different skills
        const double lastHitWeight = 0.25;
        const double dodgeWeight = 0.30;
        const double positioningWeight = 0.25;
        const double survivalWeight = 0.20;

        var survivalScore = Math.Max(0, 100 - (Deaths * 20) - (DamagePerMinute / 10));

        var weighted = PositioningScore * positioningWeight + survivalScore * survivalWeight;
        var totalWeight = positioningWeight + survivalWeight;

        // Skills with no data yet are left out instead of counting as 0% or 100%
        if (RecentMinions > 0)
        {
            weighted += RecentLastHitPercentage * lastHitWeight;
            totalWeight += lastHitWeight;
        }

        if (RecentSkillshots > 0)
        {
            weighted += RecentDodgePercentage * dodgeWeight;
            totalWeight += dodgeWeight;
        }

        return weighted / totalWeight;
    }

    /// <summary>
    /// Get the weakest skill area based on current metrics
    /// </summary>
    public string GetWeakestArea()
    {
        var scores = new Dictionary<string, double>
        {
            { "LastHit", LastHitPercentage },
            { "Dodge", DodgePercentage },
            { "Positioning", PositioningScore },
            { "Survival", Math.Max(0, 100 - Deaths * 20) }
        };

        return scores.MinBy(kvp => kvp.Value).Key;
    }

    /// <summary>
    /// Create an empty metrics object for a new session
    /// </summary>
    public static GameMetrics Empty(Guid sessionId) => new()
    {
        SessionId = sessionId,
        Timestamp = DateTime.UtcNow,
        GameTimeSeconds = 0,
        CurrentHealthPercentage = 100,
        PositioningScore = 50
    };
}