using AiAgents.MobaCoach.Domain.Enums;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Domain.Entities;

/// <summary>
/// A training session - persisted to database.
/// Contains all state and history for one training session.
/// </summary>
public class TrainingSession
{
    /// <summary>
    /// Unique identifier
    /// </summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>
    /// Player identifier (for multi-user scenarios)
    /// </summary>
    public string PlayerId { get; init; } = "default";

    /// <summary>
    /// When the session was created
    /// </summary>
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;

    /// <summary>
    /// When the session was started (game began)
    /// </summary>
    public DateTime? StartedAt { get; set; }

    /// <summary>
    /// When the session ended
    /// </summary>
    public DateTime? EndedAt { get; set; }

    /// <summary>
    /// Current status of the session
    /// </summary>
    public SessionStatus Status { get; set; } = SessionStatus.Initializing;

    /// <summary>
    /// Current drill type being practiced
    /// </summary>
    public DrillType CurrentDrill { get; set; } = DrillType.None;

    /// <summary>
    /// Current difficulty level
    /// </summary>
    public DifficultyLevel DifficultyLevel { get; set; } = DifficultyLevel.Beginner;

    /// <summary>
    /// Total game time elapsed in seconds
    /// </summary>
    public double GameTimeSeconds { get; set; } = 0;

    /// <summary>
    /// Number of ticks processed
    /// </summary>
    public long TickCount { get; set; } = 0;

    // ========== ACCUMULATED METRICS ==========

    /// <summary>
    /// Total minions that have died
    /// </summary>
    public int TotalMinionDeaths { get; set; }

    /// <summary>
    /// Minions successfully last-hit
    /// </summary>
    public int SuccessfulLastHits { get; set; }

    /// <summary>
    /// Total skillshots fired at player
    /// </summary>
    public int TotalSkillshotsFired { get; set; }

    /// <summary>
    /// Skillshots successfully dodged
    /// </summary>
    public int SkillshotsDodged { get; set; }

    /// <summary>
    /// Total damage taken
    /// </summary>
    public int TotalDamageTaken { get; set; }

    /// <summary>
    /// Number of deaths
    /// </summary>
    public int Deaths { get; set; }

    /// <summary>
    /// Total abilities used
    /// </summary>
    public int TotalAbilitiesUsed { get; set; }

    /// <summary>
    /// Abilities that hit a target
    /// </summary>
    public int AbilitiesHit { get; set; }

    /// <summary>
    /// Total enemies killed
    /// </summary>
    public int EnemiesKilled { get; set; }

    // ========== COACH AGENT TRACKING ==========

    /// <summary>
    /// Number of times difficulty was adjusted
    /// </summary>
    public int DifficultyAdjustments { get; set; }

    /// <summary>
    /// Number of times drill was changed
    /// </summary>
    public int DrillChanges { get; set; }

    /// <summary>
    /// Number of advice tips given
    /// </summary>
    public int AdviceGiven { get; set; }

    /// <summary>
    /// Iterations on current drill without improvement
    /// </summary>
    public int IterationsWithoutImprovement { get; set; }

    /// <summary>
    /// Consecutive evaluations where player performed well (for gradual difficulty increase)
    /// </summary>
    public int ConsecutiveGoodEvaluations { get; set; }

    /// <summary>
    /// Last recorded overall score (for improvement tracking)
    /// </summary>
    public double LastRecordedScore { get; set; }

    /// <summary>
    /// Best overall score achieved this session
    /// </summary>
    public double BestScore { get; set; }

    // ========== NAVIGATION ==========

    /// <summary>
    /// Metrics snapshots taken during session (for history/analysis)
    /// </summary>
    public List<MetricsSnapshot> MetricsHistory { get; init; } = new();

    /// <summary>
    /// Advice given during session
    /// </summary>
    public List<CoachAdvice> AdviceHistory { get; init; } = new();

    // ========== CALCULATED PROPERTIES ==========

    /// <summary>
    /// Session duration
    /// </summary>
    public TimeSpan Duration => EndedAt.HasValue && StartedAt.HasValue
        ? EndedAt.Value - StartedAt.Value
        : StartedAt.HasValue
            ? DateTime.UtcNow - StartedAt.Value
            : TimeSpan.Zero;

    /// <summary>
    /// Last-hit percentage
    /// </summary>
    public double LastHitPercentage => TotalMinionDeaths > 0
        ? (SuccessfulLastHits * 100.0 / TotalMinionDeaths)
        : 0;

    /// <summary>
    /// Dodge percentage
    /// </summary>
    public double DodgePercentage => TotalSkillshotsFired > 0
        ? (SkillshotsDodged * 100.0 / TotalSkillshotsFired)
        : 100;

    /// <summary>
    /// CS per minute
    /// </summary>
    public double CsPerMinute => GameTimeSeconds > 0
        ? (SuccessfulLastHits * 60.0 / GameTimeSeconds)
        : 0;

    // ========== METHODS ==========

    /// <summary>
    /// Start the session
    /// </summary>
    public void Start()
    {
        StartedAt = DateTime.UtcNow;
        Status = SessionStatus.Active;
    }

    /// <summary>
    /// Pause the session
    /// </summary>
    public void Pause()
    {
        Status = SessionStatus.Paused;
    }

    /// <summary>
    /// Resume the session
    /// </summary>
    public void Resume()
    {
        Status = SessionStatus.Active;
    }

    /// <summary>
    /// End the session
    /// </summary>
    public void End(bool cancelled = false)
    {
        EndedAt = DateTime.UtcNow;
        Status = cancelled ? SessionStatus.Cancelled : SessionStatus.Completed;
    }

    /// <summary>
    /// Record a metrics snapshot
    /// </summary>
    public void RecordMetrics(GameMetrics metrics)
    {
        MetricsHistory.Add(new MetricsSnapshot
        {
            SessionId = Id,
            Timestamp = DateTime.UtcNow,
            GameTimeSeconds = metrics.GameTimeSeconds,
            LastHitPercentage = metrics.RecentLastHitPercentage,
            DodgePercentage = metrics.RecentDodgePercentage,
            PositioningScore = metrics.PositioningScore,
            OverallScore = metrics.OverallScore
        });

        // Update best score
        if (metrics.OverallScore > BestScore)
        {
            BestScore = metrics.OverallScore;
        }
    }

    /// <summary>
    /// Record advice given by the coach
    /// </summary>
    public CoachAdvice RecordAdvice(string advice, string reason, string adviceKey)
    {
        var record = new CoachAdvice
        {
            AdviceKey = adviceKey,
            GameTimeSeconds = GameTimeSeconds,
            SessionId = Id,
            Timestamp = DateTime.UtcNow,
            Advice = advice,
            Reason = reason,
            CurrentDrill = CurrentDrill,
            CurrentDifficulty = DifficultyLevel
        };
        AdviceHistory.Add(record);
        AdviceGiven++;
        return record;
    }

    /// <summary>
    /// Get current metrics as a GameMetrics object
    /// </summary>
    public GameMetrics GetCurrentMetrics()
    {
        return new GameMetrics
        {
            SessionId = Id,
            Timestamp = DateTime.UtcNow,
            GameTimeSeconds = GameTimeSeconds,
            TotalMinionDeaths = TotalMinionDeaths,
            SuccessfulLastHits = SuccessfulLastHits,
            TotalSkillshotsFired = TotalSkillshotsFired,
            SkillshotsDodged = SkillshotsDodged,
            TotalDamageTaken = TotalDamageTaken,
            Deaths = Deaths,
            TotalAbilitiesUsed = TotalAbilitiesUsed,
            AbilitiesHit = AbilitiesHit
        };
    }
}

/// <summary>
/// A snapshot of metrics at a point in time (for graphing progress)
/// </summary>
public class MetricsSnapshot
{
    public int Id { get; init; }
    public Guid SessionId { get; init; }
    public DateTime Timestamp { get; init; }
    public double GameTimeSeconds { get; init; }
    public double LastHitPercentage { get; init; }
    public double DodgePercentage { get; init; }
    public double PositioningScore { get; init; }
    public double OverallScore { get; init; }
}

/// <summary>
/// A record of advice given by the coach agent
/// </summary>
public class CoachAdvice
{
    public int Id { get; init; }
    public Guid SessionId { get; init; }
    public DateTime Timestamp { get; init; }
    public string Advice { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
    public DrillType CurrentDrill { get; init; }
    public DifficultyLevel CurrentDifficulty { get; init; }
    public string AdviceKey { get; init; } = string.Empty;
    public double GameTimeSeconds { get; init; }

    /// <summary>
    /// Whether the player's result improved after the advice (null = not enough happened to tell)
    /// </summary>
    public bool? WasEffective { get; set; }

    /// <summary>
    /// Set when a stored record has changed (not a database column)
    /// </summary>
    public bool NeedsSave { get; set; }
}

/// <summary>
/// What the coach has learned about one type of advice for one player.
/// Stored in the database, so it carries over between sessions.
/// </summary>
public class AdviceEffectiveness
{
    public string PlayerId { get; init; } = string.Empty;

    public string AdviceKey { get; init; } = string.Empty;

    /// <summary>
    /// How often the outcome of this advice could be judged
    /// </summary>
    public int TimesGiven { get; set; }

    public int TimesEffective { get; set; }

    /// <summary>
    /// Estimated chance that the advice helps. Starts at 50% and moves with evidence
    /// (mean of a Beta(1,1) prior), so one lucky result does not count as certainty.
    /// </summary>
    public double EffectivenessRate => (TimesEffective + 1.0) / (TimesGiven + 2.0);
}
