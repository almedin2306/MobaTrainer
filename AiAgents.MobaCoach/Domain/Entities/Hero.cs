using AiAgents.MobaCoach.Domain.Rules;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Domain.Entities;

/// <summary>
/// The player's hero character on the game grid.
/// </summary>
public class Hero
{
    /// <summary>
    /// Seconds without damage before health starts to recover in the safe zone
    /// </summary>
    public const double RecoveryDelay = 4.0;

    public const double RecoveryPerSecond = 20.0;

    public double TimeSinceLastDamage { get; private set; } = 999;

    private double _pendingHealing;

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
    public int MaxHealth { get; init; } = 500;

    /// <summary>
    /// Current health points
    /// </summary>
    public int CurrentHealth { get; set; }

    /// <summary>
    /// Base attack damage
    /// </summary>
    public int AttackDamage { get; set; } = 50;

    /// <summary>
    /// Attack range in grid cells
    /// </summary>
    public int AttackRange { get; init; } = 2;

    /// <summary>
    /// Movement speed (cells per second)
    /// </summary>
    public double MoveSpeed { get; init; } = 5.0;

    /// <summary>
    /// Time since the last step (seconds)
    /// </summary>
    public double TimeSinceLastMove { get; set; } = 999;

    /// <summary>
    /// Whether enough time has passed to take another step
    /// </summary>
    public bool CanMove => Cooldown.IsOver(TimeSinceLastMove, 1.0 / MoveSpeed);

    /// <summary>
    /// Time between attacks (seconds)
    /// </summary>
    public double AttackCooldown { get; init; } = 0.8;

    /// <summary>
    /// Time since last attack
    /// </summary>
    public double TimeSinceLastAttack { get; set; } = 999;

    /// <summary>
    /// Ability 1 cooldown (seconds) - Long-range last-hit
    /// </summary>
    public double Ability1Cooldown { get; init; } = 15.0;

    /// <summary>
    /// Time remaining on Ability 1 cooldown
    /// </summary>
    public double Ability1CooldownRemaining { get; set; } = 0;

    /// <summary>
    /// Ability 2 cooldown (seconds) - Double dash
    /// </summary>
    public double Ability2Cooldown { get; init; } = 20.0;

    /// <summary>
    /// Time remaining on Ability 2 cooldown
    /// </summary>
    public double Ability2CooldownRemaining { get; set; } = 0;

    /// <summary>
    /// Check if hero is alive
    /// </summary>
    public bool IsAlive => CurrentHealth > 0;

    /// <summary>
    /// Check if hero can attack
    /// </summary>
    public bool CanAttack => Cooldown.IsOver(TimeSinceLastAttack, AttackCooldown);

    /// <summary>
    /// Check if ability 1 is ready
    /// </summary>
    public bool CanUseAbility1 => Ability1CooldownRemaining <= 0;

    /// <summary>
    /// Check if ability 2 is ready
    /// </summary>
    public bool CanUseAbility2 => Ability2CooldownRemaining <= 0;

    /// <summary>
    /// Health percentage (0-100)
    /// </summary>
    public double HealthPercentage => MaxHealth > 0 ? (CurrentHealth * 100.0 / MaxHealth) : 0;

    /// <summary>
    /// Initialize the hero at starting position
    /// </summary>
    public void Initialize(Position startPosition)
    {
        Position = startPosition;
        CurrentHealth = MaxHealth;
        TimeSinceLastAttack = AttackCooldown; // Can attack immediately
        TimeSinceLastMove = 999;
        TimeSinceLastDamage = 999;
        _pendingHealing = 0;
        Ability1CooldownRemaining = 0;
        Ability2CooldownRemaining = 0;
    }

    /// <summary>
    /// Take damage from an attack
    /// </summary>
    public void TakeDamage(int damage)
    {
        CurrentHealth = Math.Max(0, CurrentHealth - damage);
        TimeSinceLastDamage = 0;
        _pendingHealing = 0;
    }

    /// <summary>
    /// Recover health while resting in the safe zone. Starts only after a few seconds without damage,
    /// so standing there does not replace dodging.
    /// </summary>
    public void Rest(double deltaTime)
    {
        if (!IsAlive || !Cooldown.IsOver(TimeSinceLastDamage, RecoveryDelay)) return;

        // Health is an integer; carry the fraction over to the next tick
        _pendingHealing += RecoveryPerSecond * deltaTime;
        var healing = (int)(_pendingHealing + 1e-9);
        _pendingHealing -= healing;
        CurrentHealth = Math.Min(MaxHealth, CurrentHealth + healing);
    }

    /// <summary>
    /// Move to a new position
    /// </summary>
    public void MoveTo(Position newPosition)
    {
        Position = newPosition;
        TimeSinceLastMove = 0;
    }

    /// <summary>
    /// Perform an attack
    /// </summary>
    public bool TryAttack()
    {
        if (!CanAttack) return false;
        TimeSinceLastAttack = 0;
        return true;
    }

    /// <summary>
    /// Use ability 1
    /// </summary>
    public bool TryUseAbility1()
    {
        if (!CanUseAbility1) return false;
        Ability1CooldownRemaining = Ability1Cooldown;
        return true;
    }

    /// <summary>
    /// Use ability 2
    /// </summary>
    public bool TryUseAbility2()
    {
        if (!CanUseAbility2) return false;
        Ability2CooldownRemaining = Ability2Cooldown;
        return true;
    }

    /// <summary>
    /// Update cooldowns based on elapsed time
    /// </summary>
    public void UpdateCooldowns(double deltaTime)
    {
        TimeSinceLastAttack += deltaTime;
        TimeSinceLastMove += deltaTime;
        TimeSinceLastDamage += deltaTime;
        Ability1CooldownRemaining = Cooldown.Reduce(Ability1CooldownRemaining, deltaTime);
        Ability2CooldownRemaining = Cooldown.Reduce(Ability2CooldownRemaining, deltaTime);
    }

    /// <summary>
    /// Check if a target is in attack range
    /// </summary>
    public bool IsInAttackRange(Position targetPosition)
    {
        return Position.ManhattanDistanceTo(targetPosition) <= AttackRange;
    }

    /// <summary>
    /// Create a default hero
    /// </summary>
    public static Hero CreateDefault()
    {
        var hero = new Hero();
        hero.Initialize(new Position(1, 2)); // Start near left side, center vertically
        return hero;
    }
}