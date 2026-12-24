using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Domain.Entities;

/// <summary>
/// A projectile fired by the hero (for Space attack or Q ability).
/// Visual representation of player attacks.
/// Uses distance-traveled tracking to ensure damage is applied even if projectile overshoots.
/// </summary>
public class HeroProjectile
{
    /// <summary>
    /// Unique identifier
    /// </summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>
    /// Starting X position
    /// </summary>
    public double StartX { get; init; }

    /// <summary>
    /// Starting Y position
    /// </summary>
    public double StartY { get; init; }

    /// <summary>
    /// Current X position (can be fractional for smooth movement)
    /// </summary>
    public double X { get; set; }

    /// <summary>
    /// Current Y position
    /// </summary>
    public double Y { get; set; }

    /// <summary>
    /// Velocity X component (cells per second)
    /// </summary>
    public double VelocityX { get; init; }

    /// <summary>
    /// Velocity Y component (cells per second)
    /// </summary>
    public double VelocityY { get; init; }

    /// <summary>
    /// Target position (where the projectile is heading)
    /// </summary>
    public Position Target { get; init; }

    /// <summary>
    /// Target entity ID (minion or enemy we're attacking)
    /// </summary>
    public Guid? TargetId { get; init; }

    /// <summary>
    /// Initial distance to target (calculated at creation)
    /// </summary>
    public double InitialDistanceToTarget { get; init; }

    /// <summary>
    /// Damage dealt on hit
    /// </summary>
    public int Damage { get; init; } = 50;

    /// <summary>
    /// Whether this is from Q ability (long range) or Space (normal attack)
    /// </summary>
    public bool IsAbilityShot { get; init; } = false;

    /// <summary>
    /// Whether the projectile is still active
    /// </summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Whether the projectile hit its target
    /// </summary>
    public bool DidHit { get; set; } = false;

    /// <summary>
    /// When the projectile was created
    /// </summary>
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;

    /// <summary>
    /// Grid position (rounded)
    /// </summary>
    public Position GridPosition => new((int)Math.Round(X), (int)Math.Round(Y));

    /// <summary>
    /// Calculate how far the projectile has traveled from its starting position
    /// </summary>
    public double DistanceTraveled
    {
        get
        {
            var dx = X - StartX;
            var dy = Y - StartY;
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }

    /// <summary>
    /// Check if projectile has reached its target by comparing distance traveled
    /// to the initial distance. Uses 90% threshold to handle floating point issues.
    /// This works even if the projectile overshoots the target!
    /// </summary>
    public bool HasReachedTarget()
    {
        // If we've traveled at least 90% of the initial distance, we've reached the target
        return DistanceTraveled >= InitialDistanceToTarget * 0.9;
    }

    /// <summary>
    /// Update projectile position based on elapsed time
    /// </summary>
    public void Update(double deltaTime)
    {
        if (!IsActive) return;

        X += VelocityX * deltaTime;
        Y += VelocityY * deltaTime;
    }

    /// <summary>
    /// Create a hero projectile aimed at a target position.
    /// Calculates velocity to travel in a straight line to the target.
    /// </summary>
    public static HeroProjectile Create(Position from, Position target, int damage, bool isAbility = false, Guid? targetId = null)
    {
        const double projectileSpeed = 12.0; // Cells per second

        // Calculate direction vector
        var dx = target.X - from.X;
        var dy = target.Y - from.Y;
        var dist = Math.Sqrt(dx * dx + dy * dy);

        // Normalize and apply speed
        double vx, vy;
        if (dist > 0.001) // Avoid division by zero
        {
            vx = (dx / dist) * projectileSpeed;
            vy = (dy / dist) * projectileSpeed;
        }
        else
        {
            // Target is at same position, just shoot right
            vx = projectileSpeed;
            vy = 0;
            dist = 0.1; // Minimum distance
        }

        return new HeroProjectile
        {
            StartX = from.X,
            StartY = from.Y,
            X = from.X,
            Y = from.Y,
            VelocityX = vx,
            VelocityY = vy,
            Target = target,
            TargetId = targetId,
            InitialDistanceToTarget = dist,
            Damage = damage,
            IsAbilityShot = isAbility
        };
    }
}