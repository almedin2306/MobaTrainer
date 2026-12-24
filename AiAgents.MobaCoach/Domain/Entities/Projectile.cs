using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Domain.Entities;

/// <summary>
/// An enemy skillshot projectile that the player must dodge.
/// </summary>
public class Projectile
{
    /// <summary>
    /// Unique identifier
    /// </summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>
    /// Current position (can be fractional for smooth movement)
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
    /// Speed of the projectile (cells per second)
    /// </summary>
    public double Speed => Math.Sqrt(VelocityX * VelocityX + VelocityY * VelocityY);

    /// <summary>
    /// Width of the projectile hitbox (grid cells)
    /// </summary>
    public double Width { get; init; } = 1.0;

    /// <summary>
    /// Damage dealt on hit
    /// </summary>
    public int Damage { get; init; } = 50;

    /// <summary>
    /// When the projectile was spawned
    /// </summary>
    public DateTime SpawnedAt { get; init; } = DateTime.UtcNow;

    /// <summary>
    /// Whether the projectile is still active
    /// </summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Whether the projectile hit the player
    /// </summary>
    public bool DidHitPlayer { get; set; } = false;

    /// <summary>
    /// Whether the projectile was successfully dodged
    /// </summary>
    public bool WasDodged { get; set; } = false;

    /// <summary>
    /// Grid position (rounded)
    /// </summary>
    public Position GridPosition => new((int)Math.Round(X), (int)Math.Round(Y));

    /// <summary>
    /// Check if projectile is within grid bounds
    /// </summary>
    public bool IsInBounds =>
        X >= -1 && X <= Position.GridWidth &&
        Y >= -1 && Y <= Position.GridHeight;

    /// <summary>
    /// Update projectile position based on elapsed time
    /// </summary>
    public void Update(double deltaTime)
    {
        if (!IsActive) return;

        X += VelocityX * deltaTime;
        Y += VelocityY * deltaTime;

        // Deactivate if out of bounds
        if (!IsInBounds)
        {
            IsActive = false;
            WasDodged = !DidHitPlayer; // If it left bounds without hitting, it was dodged
        }
    }

    /// <summary>
    /// Check if the projectile collides with a position
    /// </summary>
    public bool CollidesWithPosition(Position targetPosition)
    {
        if (!IsActive) return false;

        // Simple collision: check if within width/2 of target
        var dx = Math.Abs(X - targetPosition.X);
        var dy = Math.Abs(Y - targetPosition.Y);

        return dx <= Width / 2.0 && dy <= Width / 2.0;
    }

    /// <summary>
    /// Mark the projectile as having hit the player
    /// </summary>
    public void RegisterHit()
    {
        DidHitPlayer = true;
        IsActive = false;
    }

    /// <summary>
    /// Create a projectile aimed at a target position
    /// </summary>
    public static Projectile CreateAimedAt(Position from, Position target, double speed, double width = 1.0, int damage = 50)
    {
        var dx = target.X - from.X;
        var dy = target.Y - from.Y;
        var dist = Math.Sqrt(dx * dx + dy * dy);

        // Normalize and apply speed
        var vx = dist > 0 ? (dx / dist) * speed : speed;
        var vy = dist > 0 ? (dy / dist) * speed : 0;

        return new Projectile
        {
            X = from.X,
            Y = from.Y,
            VelocityX = vx,
            VelocityY = vy,
            Width = width,
            Damage = damage
        };
    }

    /// <summary>
    /// Create a projectile moving in a specific direction
    /// </summary>
    public static Projectile CreateDirectional(Position from, double angle, double speed, double width = 1.0, int damage = 50)
    {
        var vx = Math.Cos(angle) * speed;
        var vy = Math.Sin(angle) * speed;

        return new Projectile
        {
            X = from.X,
            Y = from.Y,
            VelocityX = vx,
            VelocityY = vy,
            Width = width,
            Damage = damage
        };
    }
}