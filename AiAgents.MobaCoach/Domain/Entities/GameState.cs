using System.Collections.Concurrent;
using AiAgents.MobaCoach.Domain.Enums;
using AiAgents.MobaCoach.Domain.Rules;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Domain.Entities;

/// <summary>
/// Current game state (transient, updated every tick).
/// This is the "world" that the agent perceives.
/// </summary>
public class GameState
{
    /// <summary>
    /// Associated session ID
    /// </summary>
    public Guid SessionId { get; init; }

    /// <summary>
    /// Current game time in seconds
    /// </summary>
    public double GameTime { get; set; }

    /// <summary>
    /// The player's hero
    /// </summary>
    public Hero Hero { get; init; } = Hero.CreateDefault();

    /// <summary>
    /// Active minions on the field
    /// </summary>
    public List<Minion> Minions { get; init; } = new();

    /// <summary>
    /// Active enemies on the field (ranged and melee)
    /// </summary>
    public List<Enemy> Enemies { get; init; } = new();

    /// <summary>
    /// Active enemy projectiles (skillshots)
    /// </summary>
    public List<Projectile> Projectiles { get; init; } = new();

    /// <summary>
    /// Active enemy (ranged) projectiles
    /// </summary>
    public List<EnemyProjectile> EnemyProjectiles { get; init; } = new();

    /// <summary>
    /// Active hero projectiles (player attacks)
    /// </summary>
    public List<HeroProjectile> HeroProjectiles { get; init; } = new();

    /// <summary>
    /// Current difficulty settings
    /// </summary>
    public DifficultySettings DifficultySettings { get; private set; } = DifficultySettings.ForLevel(DifficultyLevel.Beginner);

    /// <summary>
    /// Current drill type
    /// </summary>
    public DrillType CurrentDrill { get; set; } = DrillType.None;

    /// <summary>
    /// Time since last minion spawn
    /// </summary>
    public double TimeSinceLastMinionSpawn { get; set; } = 999;

    /// <summary>
    /// Time since last skillshot
    /// </summary>
    public double TimeSinceLastSkillshot { get; set; } = 999;

    /// <summary>
    /// Time since last enemy spawn
    /// </summary>
    public double TimeSinceLastEnemySpawn { get; set; } = 0;

    /// <summary>
    /// Random number generator for game mechanics
    /// </summary>
    /// <summary>
    /// Source of randomness; inject a seeded instance for reproducible simulations
    /// </summary>
    public Random Random { get; init; } = new();

    /// <summary>
    /// Queue of pending player actions
    /// </summary>
    public ConcurrentQueue<PlayerAction> PendingActions { get; init; } = new();

    /// <summary>
    /// Cell the hero is walking to, one step at a time (null = standing still)
    /// </summary>
    public Position? MoveTarget { get; set; }

    /// <summary>
    /// Seconds until the next enemy spawn, drawn once per spawn
    /// </summary>
    public double NextEnemySpawnInterval { get; set; }

    /// <summary>
    /// Outcome of the most recent minions (true = last-hit, false = missed)
    /// </summary>
    public RollingWindow RecentLastHits { get; } = new(10);

    /// <summary>
    /// Outcome of the most recent skillshots (true = dodged, false = hit)
    /// </summary>
    public RollingWindow RecentDodges { get; } = new(10);

    /// <summary>
    /// Positioning score smoothed over the last few seconds
    /// </summary>
    public double SmoothedPositioning { get; set; } = 50;

    public long TotalTicks { get; set; }
    public long SafeZoneTicks { get; set; }
    public int DangerZoneEntries { get; set; }

    /// <summary>
    /// Whether the game is paused
    /// </summary>
    public bool IsPaused { get; set; } = false;

    // ========== STAT TRACKING (for this tick) ==========

    /// <summary>
    /// Minions killed this tick
    /// </summary>
    public int MinionsKilledThisTick { get; set; }

    /// <summary>
    /// Minions last-hit by player this tick
    /// </summary>
    public int LastHitsThisTick { get; set; }

    /// <summary>
    /// Skillshots that hit player this tick
    /// </summary>
    public int SkillshotsHitThisTick { get; set; }

    /// <summary>
    /// Skillshots dodged this tick
    /// </summary>
    public int SkillshotsDodgedThisTick { get; set; }

    /// <summary>
    /// Damage taken this tick
    /// </summary>
    public int DamageTakenThisTick { get; set; }

    /// <summary>
    /// Whether Ability 1 was used this tick
    /// </summary>
    public bool Ability1UsedThisTick { get; set; }

    /// <summary>
    /// Whether Ability 2 was used this tick
    /// </summary>
    public bool Ability2UsedThisTick { get; set; }

    /// <summary>
    /// Whether double dash is active (from Ability 2)
    /// </summary>
    public bool DoubleDashActive { get; set; }

    /// <summary>
    /// Enemies killed this tick
    /// </summary>
    public int EnemiesKilledThisTick { get; set; }

    // ========== METHODS ==========

    /// <summary>
    /// Switch difficulty and start measuring from scratch: results from the old level
    /// say nothing about how the player copes with the new one
    /// </summary>
    public void ApplyDifficulty(DifficultyLevel level)
    {
        DifficultySettings = DifficultySettings.ForLevel(level);
        Hero.AttackDamage = DifficultySettings.HeroDamage;
        RecentLastHits.Clear();
        RecentDodges.Clear();
    }

    /// <summary>
    /// Reset per-tick stats
    /// </summary>
    public void ResetTickStats()
    {
        MinionsKilledThisTick = 0;
        LastHitsThisTick = 0;
        SkillshotsHitThisTick = 0;
        SkillshotsDodgedThisTick = 0;
        DamageTakenThisTick = 0;
        Ability1UsedThisTick = false;
        Ability2UsedThisTick = false;
        EnemiesKilledThisTick = 0;
    }

    /// <summary>
    /// Add a player action to the queue
    /// </summary>
    public void EnqueueAction(PlayerAction action)
    {
        // A held key or a misbehaving client must not build an unbounded backlog
        if (PendingActions.Count >= 20) return;
        PendingActions.Enqueue(action);
    }

    /// <summary>
    /// Spawn an enemy (randomly ranged or melee)
    /// </summary>
    public void SpawnEnemy()
    {
        // Find a free position on the right side
        var occupiedPositions = new HashSet<Position>();
        foreach (var m in Minions.Where(m => m.IsAlive))
            occupiedPositions.Add(m.Position);
        foreach (var e in Enemies.Where(e => e.IsAlive))
            occupiedPositions.Add(e.Position);
        occupiedPositions.Add(Hero.Position);

        // Try to find an unoccupied position
        var availableYPositions = Enumerable.Range(0, Position.GridHeight)
            .Where(y => !occupiedPositions.Contains(new Position(Position.GridWidth - 1, y)))
            .ToList();

        if (availableYPositions.Count == 0) return;

        var y = availableYPositions[Random.Next(availableYPositions.Count)];
        var position = new Position(Position.GridWidth - 1, y);

        // Randomly choose enemy type
        var isRanged = Random.NextDouble() < 0.5;
        var attackSpeedMultiplier = DifficultySettings.EnemyAttackSpeedMultiplier;

        var enemy = isRanged
            ? Enemy.CreateRanged(position, attackSpeedMultiplier)
            : Enemy.CreateMelee(position, attackSpeedMultiplier);

        Enemies.Add(enemy);
        TimeSinceLastEnemySpawn = 0;
    }

    /// <summary>
    /// Get enemies threatening the player (in attack range or close)
    /// </summary>
    public IEnumerable<Enemy> GetThreateningEnemies()
    {
        return Enemies
            .Where(e => e.IsAlive)
            .Where(e => e.Position.ManhattanDistanceTo(Hero.Position) <= e.AttackRange + 2);
    }

    /// <summary>
    /// Get the next player action, if any
    /// </summary>
    public PlayerAction? DequeueAction()
    {
        return PendingActions.TryDequeue(out var action) ? action : null;
    }

    /// <summary>
    /// Spawn a minion based on current drill and difficulty
    /// </summary>
    public void SpawnMinion()
    {
        // Find a free position on the right side
        var occupiedPositions = Minions
            .Where(m => m.IsAlive)
            .Select(m => m.Position)
            .ToHashSet();

        // Also avoid hero position
        occupiedPositions.Add(Hero.Position);

        // Try to find an unoccupied Y position
        var availableYPositions = Enumerable.Range(0, Position.GridHeight)
            .Where(y => !occupiedPositions.Contains(new Position(Position.GridWidth - 2, y)))
            .ToList();

        if (availableYPositions.Count == 0)
        {
            // All positions occupied, don't spawn
            return;
        }

        var y = availableYPositions[Random.Next(availableYPositions.Count)];
        var minion = Minion.CreateEnemy(
            new Position(Position.GridWidth - 2, y),
            DifficultySettings.MinionHp
        );
        Minions.Add(minion);
        TimeSinceLastMinionSpawn = 0;
    }

    /// <summary>
    /// Fire a skillshot at the hero
    /// </summary>
    public void FireSkillshot()
    {
        // Fire from right side aimed at hero
        var spawnX = Position.GridWidth - 1;
        var spawnY = Random.Next(0, Position.GridHeight);

        var projectile = Projectile.CreateAimedAt(
            new Position(spawnX, spawnY),
            Hero.Position,
            DifficultySettings.SkillshotSpeed,
            DifficultySettings.SkillshotWidth,
            50
        );

        Projectiles.Add(projectile);
        TimeSinceLastSkillshot = 0;
    }

    /// <summary>
    /// Get the closest enemy minion to the hero
    /// </summary>
    public Minion? GetClosestMinion()
    {
        return Minions
            .Where(m => m.IsAlive && m.IsEnemy)
            .OrderBy(m => Hero.Position.ManhattanDistanceTo(m.Position))
            .FirstOrDefault();
    }

    /// <summary>
    /// Get minions that are in last-hit range
    /// </summary>
    public IEnumerable<Minion> GetLastHittableMinions()
    {
        return Minions
            .Where(m => m.IsAlive && m.IsEnemy && m.IsLastHittable(Hero.AttackDamage))
            .Where(m => Hero.IsInAttackRange(m.Position));
    }

    /// <summary>
    /// Get incoming projectiles that threaten the hero
    /// </summary>
    public IEnumerable<Projectile> GetThreateningProjectiles()
    {
        return Projectiles
            .Where(p => p.IsActive)
            .Where(p => WillProjectileHitPosition(p, Hero.Position, 1.5)); // 1.5 seconds lookahead
    }

    /// <summary>
    /// Predict if a projectile will hit a position within time window
    /// </summary>
    public bool WillProjectileHitPosition(Projectile projectile, Position position, double timeWindow)
    {
        return ThreatForecast.TimeToImpact(projectile, position) <= timeWindow;
    }

    /// <summary>
    /// Calculate average distance from all threats
    /// </summary>
    public double CalculateAverageDistanceFromThreats()
    {
        var threats = Projectiles.Where(p => p.IsActive).ToList();
        if (!threats.Any()) return Position.GridWidth; // Max distance if no threats

        return threats.Average(p => Hero.Position.EuclideanDistanceTo(p.GridPosition));
    }

    /// <summary>
    /// Initialize the game state for a new session
    /// </summary>
    public static GameState CreateNew(Guid sessionId, DifficultyLevel difficulty = DifficultyLevel.Beginner, Random? random = null)
    {
        var state = new GameState
        {
            SessionId = sessionId,
            GameTime = 0,
            Random = random ?? new Random()
        };

        state.ApplyDifficulty(difficulty);
        state.Hero.Initialize(new Position(1, 2));
        return state;
    }
}

/// <summary>
/// A player action received from input
/// </summary>
public record PlayerAction
{
    public PlayerActionType Type { get; init; }
    public Position? TargetPosition { get; init; }

    /// <summary>
    /// Keyboard step (dx, dy), resolved against the hero position when the action is processed
    /// </summary>
    public (int Dx, int Dy)? Direction { get; init; }

    public Guid? TargetId { get; init; }
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;
}