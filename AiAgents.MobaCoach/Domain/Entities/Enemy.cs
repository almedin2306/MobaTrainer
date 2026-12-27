using AiAgents.MobaCoach.Domain.Rules;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Domain.Entities;

/// <summary>
/// Enemy type enumeration
/// </summary>
public enum EnemyType
{
    /// <summary>
    /// Ranged enemy - same range as player, needs 2 hits to kill, faster attack
    /// </summary>
    Ranged,

    /// <summary>
    /// Melee enemy - must be adjacent to attack, needs 3-4 hits to kill, slower but more damage
    /// </summary>
    Melee
}

/// <summary>
/// An enemy that chases and attacks the player.
/// Two types: Ranged (shoots from distance) and Melee (attacks up close).
/// </summary>
public class Enemy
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
    /// Enemy type (Ranged or Melee)
    /// </summary>
    public EnemyType Type { get; init; }

    /// <summary>
    /// Maximum health points
    /// </summary>
    public int MaxHealth { get; init; }

    /// <summary>
    /// Current health points
    /// </summary>
    public int CurrentHealth { get; set; }

    /// <summary>
    /// Attack damage dealt to player
    /// </summary>
    public int AttackDamage { get; init; }

    /// <summary>
    /// Attack range (grid cells) - 2 for ranged, 1 for melee
    /// </summary>
    public int AttackRange { get; init; }

    /// <summary>
    /// Movement speed (cells per second)
    /// </summary>
    public double MoveSpeed { get; init; }

    /// <summary>
    /// Time between attacks (seconds)
    /// </summary>
    public double AttackCooldown { get; init; }

    /// <summary>
    /// Time since last attack
    /// </summary>
    public double TimeSinceLastAttack { get; set; } = 0;

    /// <summary>
    /// Time since last movement
    /// </summary>
    public double TimeSinceLastMove { get; set; } = 0;

    /// <summary>
    /// Movement interval (how often enemy moves one cell)
    /// </summary>
    public double MoveInterval => 1.0 / MoveSpeed;

    /// <summary>
    /// When this enemy was spawned
    /// </summary>
    public DateTime SpawnedAt { get; init; } = DateTime.UtcNow;

    /// <summary>
    /// Check if enemy is alive
    /// </summary>
    public bool IsAlive => CurrentHealth > 0;

    /// <summary>
    /// Check if enemy can attack
    /// </summary>
    public bool CanAttack => Cooldown.IsOver(TimeSinceLastAttack, AttackCooldown);

    /// <summary>
    /// Health percentage (0-100)
    /// </summary>
    public double HealthPercentage => MaxHealth > 0 ? (CurrentHealth * 100.0 / MaxHealth) : 0;

    /// <summary>
    /// Check if target is in attack range.
    /// For melee (range 0): must be on SAME position.
    /// For ranged: uses Manhattan distance.
    /// </summary>
    public bool IsInAttackRange(Position targetPosition)
    {
        if (AttackRange == 0)
        {
            // Melee: must be on exact same position
            return Position == targetPosition;
        }
        return Position.ManhattanDistanceTo(targetPosition) <= AttackRange;
    }

    /// <summary>
    /// Check if enemy should keep chasing (not yet at attack position)
    /// </summary>
    public bool ShouldChase(Position targetPosition)
    {
        if (Type == EnemyType.Melee)
        {
            // Melee keeps chasing until on same position
            return Position != targetPosition;
        }
        // Ranged stops when in attack range
        return !IsInAttackRange(targetPosition);
    }

    /// <summary>
    /// Take damage from player attack
    /// </summary>
    public void TakeDamage(int damage)
    {
        CurrentHealth = Math.Max(0, CurrentHealth - damage);
    }

    /// <summary>
    /// Perform an attack (resets cooldown)
    /// </summary>
    public bool TryAttack()
    {
        if (!CanAttack) return false;
        TimeSinceLastAttack = 0;
        return true;
    }

    /// <summary>
    /// Update timers
    /// </summary>
    public void Update(double deltaTime)
    {
        TimeSinceLastAttack += deltaTime;
        TimeSinceLastMove += deltaTime;
    }

    /// <summary>
    /// Move towards a target position (one step at a time, respecting move speed)
    /// </summary>
    public bool TryMoveTowards(Position target, double deltaTime)
    {
        if (!Cooldown.IsOver(TimeSinceLastMove, MoveInterval)) return false;

        var newPos = Position.MoveTowards(target);
        if (newPos != Position)
        {
            Position = newPos;
            TimeSinceLastMove = 0;
            return true;
        }
        return false;
    }

    /// <summary>
    /// Create a ranged enemy
    /// Ranged: 2 range, 100 HP (2 hits to kill with 50 dmg), faster attacks, faster movement
    /// </summary>
    public static Enemy CreateRanged(Position position, double attackSpeedMultiplier = 1.0)
    {
        return new Enemy
        {
            Position = position,
            Type = EnemyType.Ranged,
            MaxHealth = 100,  // 2 hits to kill
            CurrentHealth = 100,
            AttackDamage = 30,
            AttackRange = 2,  // Same as player
            MoveSpeed = 1.5,  // Faster than melee
            AttackCooldown = 2.0 / attackSpeedMultiplier  // Base 2 seconds, scales with difficulty
        };
    }

    /// <summary>
    /// Create a melee enemy
    /// Melee: 0 range (must be on same position), 150-200 HP (3-4 hits), slower but more damage
    /// </summary>
    public static Enemy CreateMelee(Position position, double attackSpeedMultiplier = 1.0)
    {
        return new Enemy
        {
            Position = position,
            Type = EnemyType.Melee,
            MaxHealth = 175,  // 3-4 hits to kill
            CurrentHealth = 175,
            AttackDamage = 60,  // More damage
            AttackRange = 0,   // Must be on SAME position as hero
            MoveSpeed = 0.8,   // Slower movement
            AttackCooldown = 2.5 / attackSpeedMultiplier  // Slower attack, scales with difficulty
        };
    }
}

/// <summary>
/// Projectile fired by a ranged enemy.
/// Uses distance-traveled tracking to ensure hits even if projectile overshoots.
/// </summary>
public class EnemyProjectile
{
    /// <summary>
    /// Distance (per axis) at which the shot hits
    /// </summary>
    public const double HitRadius = 0.6;

    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid SourceEnemyId { get; init; }
    public double StartX { get; init; }
    public double StartY { get; init; }
    public double X { get; set; }
    public double Y { get; set; }
    public double VelocityX { get; init; }
    public double VelocityY { get; init; }
    public Position Target { get; init; }
    public double InitialDistanceToTarget { get; init; }
    public int Damage { get; init; }
    public bool IsActive { get; set; } = true;
    public bool DidHit { get; set; } = false;

    public Position GridPosition => new((int)Math.Round(X), (int)Math.Round(Y));

    /// <summary>
    /// Calculate how far the projectile has traveled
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
    /// Check if projectile has traveled far enough to reach target
    /// </summary>
    public bool HasReachedTarget()
    {
        return DistanceTraveled >= InitialDistanceToTarget * 0.9;
    }

    /// <summary>
    /// Check collision with a position (for hero hit detection)
    /// </summary>
    public bool CollidesWithPosition(Position pos)
    {
        var dx = Math.Abs(X - pos.X);
        var dy = Math.Abs(Y - pos.Y);
        return dx < HitRadius && dy < HitRadius;
    }

    public void Update(double deltaTime)
    {
        if (!IsActive) return;
        X += VelocityX * deltaTime;
        Y += VelocityY * deltaTime;
    }

    public static EnemyProjectile Create(Enemy source, Position target)
    {
        const double speed = 6.0;
        var dx = target.X - source.Position.X;
        var dy = target.Y - source.Position.Y;
        var dist = Math.Sqrt(dx * dx + dy * dy);

        double vx, vy;
        if (dist > 0.001)
        {
            vx = (dx / dist) * speed;
            vy = (dy / dist) * speed;
        }
        else
        {
            vx = speed;
            vy = 0;
            dist = 0.1;
        }

        return new EnemyProjectile
        {
            SourceEnemyId = source.Id,
            StartX = source.Position.X,
            StartY = source.Position.Y,
            X = source.Position.X,
            Y = source.Position.Y,
            VelocityX = vx,
            VelocityY = vy,
            Target = target,
            InitialDistanceToTarget = dist,
            Damage = source.AttackDamage
        };
    }
}