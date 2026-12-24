using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Domain.Entities;

/// <summary>
/// A minion that the player practices last-hitting.
/// Minions lose health over time (simulating allied minion attacks).
/// </summary>
public class Minion
{
    /// <summary>
    /// Unique identifier
    /// </summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>
    /// Current position on the grid
    /// </summary>
    public Position Position { get; set; }

    /// <summary>
    /// Maximum health points
    /// </summary>
    public int MaxHealth { get; init; }

    /// <summary>
    /// Current health points
    /// </summary>
    public int CurrentHealth { get; set; }

    /// <summary>
    /// Whether this is an enemy minion (to last-hit) or allied
    /// </summary>
    public bool IsEnemy { get; init; }

    /// <summary>
    /// Gold reward for last-hitting
    /// </summary>
    public int GoldValue { get; init; } = 20;

    /// <summary>
    /// Rate at which minion loses health over time (HP per second)
    /// Simulates allied minions attacking it
    /// </summary>
    public double HealthDecayRate { get; init; } = 15;

    /// <summary>
    /// Movement speed (cells per second)
    /// </summary>
    public double MoveSpeed { get; init; } = 1.5;

    /// <summary>
    /// When this minion was spawned
    /// </summary>
    public DateTime SpawnedAt { get; init; } = DateTime.UtcNow;

    /// <summary>
    /// Whether the minion was last-hit by the player (vs dying to decay)
    /// </summary>
    public bool WasLastHit { get; set; } = false;

    /// <summary>
    /// Check if minion is alive
    /// </summary>
    public bool IsAlive => CurrentHealth > 0;

    /// <summary>
    /// Health percentage (0-100)
    /// </summary>
    public double HealthPercentage => MaxHealth > 0 ? (CurrentHealth * 100.0 / MaxHealth) : 0;

    /// <summary>
    /// Check if minion is in "last-hit window" (low enough HP to kill with one hit)
    /// The threshold is stricter - minion must have HP <= 75% of hero damage
    /// This makes last-hitting more skillful
    /// </summary>
    public bool IsLastHittable(int heroDamage)
    {
        // Minion must be alive and have HP low enough that it will die from one hit
        // But also not too high - we use 75% of hero damage as threshold for "clean" last-hit
        var threshold = (int)(heroDamage * 0.75);
        return CurrentHealth <= threshold && CurrentHealth > 0 && IsAlive;
    }

    /// <summary>
    /// Take damage from an attack
    /// </summary>
    public void TakeDamage(int damage, bool isPlayerAttack)
    {
        CurrentHealth = Math.Max(0, CurrentHealth - damage);
        if (!IsAlive && isPlayerAttack)
        {
            WasLastHit = true;
        }
    }

    /// <summary>
    /// Update minion state based on elapsed time
    /// </summary>
    public void Update(double deltaTime)
    {
        // Minion health decays over time (allied minions attacking)
        if (IsAlive && IsEnemy)
        {
            var decay = (int)(HealthDecayRate * deltaTime);
            CurrentHealth = Math.Max(0, CurrentHealth - decay);
        }
    }

    /// <summary>
    /// Move the minion (typically towards enemy base)
    /// </summary>
    public void MoveTowards(Position target, double deltaTime)
    {
        // Simple movement: move towards target based on speed
        var distanceToMove = MoveSpeed * deltaTime;
        var dx = target.X - Position.X;
        var dy = target.Y - Position.Y;
        var totalDist = Math.Sqrt(dx * dx + dy * dy);

        if (totalDist > 0.1)
        {
            var moveX = (int)Math.Round(dx / totalDist * distanceToMove);
            var moveY = (int)Math.Round(dy / totalDist * distanceToMove);
            Position = new Position(Position.X + moveX, Position.Y + moveY);
        }
    }

    /// <summary>
    /// Create an enemy minion at specified position
    /// </summary>
    public static Minion CreateEnemy(Position position, int hp = 100)
    {
        return new Minion
        {
            Position = position,
            MaxHealth = hp,
            CurrentHealth = hp,
            IsEnemy = true,
            GoldValue = 20
        };
    }
}