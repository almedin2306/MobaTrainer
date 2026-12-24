using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using AiAgents.Core.Abstractions;
using AiAgents.MobaCoach.Application.DTOs;
using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Enums;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Application.Runners;

/// <summary>
/// Game Tick Runner - updates the game simulation each tick.
/// Handles minion spawning, projectile movement, collision detection, and player actions.
/// </summary>
public class GameTickRunner : IAgentRunner<GameTickResult>
{
    private readonly IGameStateService _gameStateService;
    private readonly IServiceProvider _serviceProvider;

    private Guid _activeSessionId;
    private readonly Random _random = new();

    /// <summary>
    /// Time step per tick in seconds
    /// </summary>
    public const double DeltaTime = 0.1; // 100ms per tick

    public bool IsActive { get; private set; } = true;

    public GameTickRunner(IGameStateService gameStateService, IServiceProvider serviceProvider)
    {
        _gameStateService = gameStateService;
        _serviceProvider = serviceProvider;
    }

    public void SetActiveSession(Guid sessionId)
    {
        _activeSessionId = sessionId;
    }

    public Task<bool> HasWorkAsync(CancellationToken ct)
    {
        if (_activeSessionId == Guid.Empty) return Task.FromResult(false);
        var state = _gameStateService.GetState(_activeSessionId);
        return Task.FromResult(state != null && !state.IsPaused);
    }

    /// <summary>
    /// Execute one game tick: update positions, check collisions, process actions.
    /// </summary>
    public async Task<GameTickResult?> StepAsync(CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();

        if (!IsActive || _activeSessionId == Guid.Empty)
            return null;

        var state = _gameStateService.GetState(_activeSessionId);
        if (state == null || state.IsPaused)
            return null;

        // Create a scope to access scoped services (ISessionService)
        using var scope = _serviceProvider.CreateScope();
        var sessionService = scope.ServiceProvider.GetRequiredService<ISessionService>();

        var session = await sessionService.GetSessionAsync(_activeSessionId, ct);
        if (session == null || session.Status != SessionStatus.Active)
            return null;

        // Reset per-tick stats
        state.ResetTickStats();

        // ============================================================
        // PROCESS PLAYER ACTIONS
        // ============================================================
        ProcessPlayerActions(state);

        // ============================================================
        // UPDATE GAME OBJECTS
        // ============================================================

        // Update hero cooldowns
        state.Hero.UpdateCooldowns(DeltaTime);

        // Update minions
        UpdateMinions(state, session);

        // Update enemy projectiles (skillshots)
        UpdateProjectiles(state, session);

        // Update hero projectiles (player attacks)
        UpdateHeroProjectiles(state);

        // Update enemies (movement, attacks)
        UpdateEnemies(state, session);

        // Update enemy projectiles
        UpdateEnemyProjectiles(state);

        // ============================================================
        // SPAWN NEW OBJECTS (based on difficulty and drill)
        // ============================================================

        // Spawn minions
        state.TimeSinceLastMinionSpawn += DeltaTime;
        if (ShouldSpawnMinion(state))
        {
            state.SpawnMinion();
        }

        // Fire skillshots
        state.TimeSinceLastSkillshot += DeltaTime;
        if (ShouldFireSkillshot(state))
        {
            state.FireSkillshot();
            session.TotalSkillshotsFired++;
        }

        // Spawn enemies
        state.TimeSinceLastEnemySpawn += DeltaTime;
        if (ShouldSpawnEnemy(state))
        {
            state.SpawnEnemy();
        }

        // ============================================================
        // UPDATE SESSION STATS
        // ============================================================
        state.GameTime += DeltaTime;
        session.GameTimeSeconds = state.GameTime;
        session.TotalMinionDeaths += state.MinionsKilledThisTick;
        session.SuccessfulLastHits += state.LastHitsThisTick;
        session.SkillshotsDodged += state.SkillshotsDodgedThisTick;
        session.TotalDamageTaken += state.DamageTakenThisTick;
        session.EnemiesKilled += state.EnemiesKilledThisTick;

        // Check for death
        if (!state.Hero.IsAlive)
        {
            session.Deaths++;
            // Respawn hero
            state.Hero.Initialize(new Position(1, 2));
        }

        await sessionService.UpdateSessionAsync(session, ct);

        stopwatch.Stop();

        // ============================================================
        // BUILD RESULT
        // ============================================================
        return new GameTickResult
        {
            TickId = Guid.NewGuid(),
            Timestamp = DateTime.UtcNow,
            Duration = stopwatch.Elapsed,
            HadWork = true,
            SessionId = _activeSessionId,
            GameTime = state.GameTime,
            HeroPosition = state.Hero.Position,
            HeroHealth = state.Hero.HealthPercentage,
            MinionsKilled = state.MinionsKilledThisTick,
            LastHits = state.LastHitsThisTick,
            SkillshotsHit = state.SkillshotsHitThisTick,
            SkillshotsDodged = state.SkillshotsDodgedThisTick,
            DamageTaken = state.DamageTakenThisTick,
            EnemiesKilled = state.EnemiesKilledThisTick,
            Minions = state.Minions
                .Where(m => m.IsAlive)
                .Select(m => new MinionState
                {
                    Id = m.Id,
                    X = m.Position.X,
                    Y = m.Position.Y,
                    HealthPercentage = m.HealthPercentage,
                    IsLastHittable = m.IsLastHittable(state.Hero.AttackDamage)
                }).ToList(),
            Enemies = state.Enemies
                .Where(e => e.IsAlive)
                .Select(e => new EnemyState
                {
                    Id = e.Id,
                    X = e.Position.X,
                    Y = e.Position.Y,
                    HealthPercentage = e.HealthPercentage,
                    Type = e.Type.ToString(),
                    CanAttack = e.CanAttack
                }).ToList(),
            Projectiles = state.Projectiles
                .Where(p => p.IsActive)
                .Select(p => new ProjectileState
                {
                    Id = p.Id,
                    X = p.X,
                    Y = p.Y,
                    VelocityX = p.VelocityX,
                    VelocityY = p.VelocityY,
                    Width = p.Width
                }).ToList(),
            EnemyProjectiles = state.EnemyProjectiles
                .Where(ep => ep.IsActive)
                .Select(ep => new EnemyProjectileState
                {
                    Id = ep.Id,
                    X = ep.X,
                    Y = ep.Y,
                    TargetX = ep.Target.X,
                    TargetY = ep.Target.Y
                }).ToList(),
            HeroProjectiles = state.HeroProjectiles
                .Where(hp => hp.IsActive)
                .Select(hp => new HeroProjectileState
                {
                    Id = hp.Id,
                    X = hp.X,
                    Y = hp.Y,
                    TargetX = hp.Target.X,
                    TargetY = hp.Target.Y,
                    IsAbilityShot = hp.IsAbilityShot
                }).ToList()
        };
    }

    /// <summary>
    /// Process pending player actions.
    /// </summary>
    private void ProcessPlayerActions(GameState state)
    {
        while (state.PendingActions.TryDequeue(out var action))
        {
            switch (action.Type)
            {
                case PlayerActionType.Move:
                    if (action.TargetPosition.HasValue)
                    {
                        var targetPos = action.TargetPosition.Value;
                        var currentPos = state.Hero.Position;
                        Position newPos;

                        // Calculate direction
                        var dx = Math.Sign(targetPos.X - currentPos.X);
                        var dy = Math.Sign(targetPos.Y - currentPos.Y);

                        // Check if double dash is active (from Ability 2)
                        if (state.DoubleDashActive)
                        {
                            // Move 2 squares in the direction (not towards target)
                            // This ensures dash works even with keyboard (1 square target)
                            if (dx != 0)
                            {
                                newPos = new Position(currentPos.X + dx * 2, currentPos.Y);
                            }
                            else if (dy != 0)
                            {
                                newPos = new Position(currentPos.X, currentPos.Y + dy * 2);
                            }
                            else
                            {
                                newPos = currentPos; // No direction, no movement
                            }
                            state.DoubleDashActive = false; // Consume the dash
                        }
                        else
                        {
                            // Normal movement (1 square)
                            newPos = currentPos.MoveTowards(targetPos);
                        }

                        // Clamp to grid bounds
                        newPos = new Position(
                            Math.Clamp(newPos.X, 0, Position.GridWidth - 1),
                            Math.Clamp(newPos.Y, 0, Position.GridHeight - 1)
                        );

                        state.Hero.MoveTo(newPos);
                    }
                    break;

                case PlayerActionType.Attack:
                    if (state.Hero.CanAttack)
                    {
                        // Find target - prioritize last-hittable minions, then enemies, then other minions
                        Minion? minionTarget = null;
                        Enemy? enemyTarget = null;

                        if (action.TargetId.HasValue)
                        {
                            minionTarget = state.Minions.FirstOrDefault(m => m.Id == action.TargetId.Value);
                            if (minionTarget == null)
                            {
                                enemyTarget = state.Enemies.FirstOrDefault(e => e.Id == action.TargetId.Value);
                            }
                        }
                        else if (action.TargetPosition.HasValue)
                        {
                            minionTarget = state.Minions.FirstOrDefault(m =>
                                m.IsAlive && m.Position == action.TargetPosition.Value);
                            if (minionTarget == null)
                            {
                                enemyTarget = state.Enemies.FirstOrDefault(e =>
                                    e.IsAlive && e.Position == action.TargetPosition.Value);
                            }
                        }
                        else
                        {
                            // Auto-target priority:
                            // 1. Last-hittable minions
                            // 2. Threatening enemies in range
                            // 3. Other minions in range
                            minionTarget = state.GetLastHittableMinions().FirstOrDefault();

                            if (minionTarget == null)
                            {
                                // Check for enemies in range
                                enemyTarget = state.Enemies
                                    .Where(e => e.IsAlive && state.Hero.IsInAttackRange(e.Position))
                                    .OrderBy(e => e.CurrentHealth)
                                    .FirstOrDefault();
                            }

                            if (minionTarget == null && enemyTarget == null)
                            {
                                // Fall back to any minion in range
                                minionTarget = state.Minions
                                    .Where(m => m.IsAlive && m.IsEnemy && state.Hero.IsInAttackRange(m.Position))
                                    .OrderBy(m => m.CurrentHealth)
                                    .FirstOrDefault();
                            }
                        }

                        // Fire at minion
                        if (minionTarget != null && state.Hero.IsInAttackRange(minionTarget.Position))
                        {
                            state.Hero.TryAttack();
                            var projectile = HeroProjectile.Create(
                                state.Hero.Position,
                                minionTarget.Position,
                                state.Hero.AttackDamage,
                                isAbility: false,
                                targetId: minionTarget.Id
                            );
                            state.HeroProjectiles.Add(projectile);
                        }
                        // Fire at enemy
                        else if (enemyTarget != null && state.Hero.IsInAttackRange(enemyTarget.Position))
                        {
                            state.Hero.TryAttack();
                            var projectile = HeroProjectile.Create(
                                state.Hero.Position,
                                enemyTarget.Position,
                                state.Hero.AttackDamage,
                                isAbility: false,
                                targetId: enemyTarget.Id
                            );
                            state.HeroProjectiles.Add(projectile);
                        }
                    }
                    break;

                case PlayerActionType.Ability1:
                    ProcessAbility1(state);
                    break;

                case PlayerActionType.Ability2:
                    ProcessAbility2(state);
                    break;
            }
        }
    }

    /// <summary>
    /// Update minion positions and health decay.
    /// </summary>
    private void UpdateMinions(GameState state, TrainingSession session)
    {
        var deadMinions = new List<Minion>();

        foreach (var minion in state.Minions)
        {
            if (!minion.IsAlive)
            {
                deadMinions.Add(minion);
                continue;
            }

            // Update health decay
            var wasAlive = minion.IsAlive;
            minion.Update(DeltaTime);

            // Check if minion died from decay (missed last-hit)
            if (wasAlive && !minion.IsAlive && !minion.WasLastHit)
            {
                state.MinionsKilledThisTick++;
            }

            // Move minion towards left side
            var targetX = 0;
            minion.MoveTowards(new Position(targetX, minion.Position.Y), DeltaTime);

            // Remove if reached end
            if (minion.Position.X <= 0)
            {
                deadMinions.Add(minion);
            }
        }

        // Clean up dead minions
        foreach (var dead in deadMinions)
        {
            state.Minions.Remove(dead);
        }
    }

    /// <summary>
    /// Update projectile positions and check for collisions.
    /// </summary>
    private void UpdateProjectiles(GameState state, TrainingSession session)
    {
        var expiredProjectiles = new List<Projectile>();

        foreach (var projectile in state.Projectiles)
        {
            // Skip already processed projectiles
            if (!projectile.IsActive)
            {
                expiredProjectiles.Add(projectile);
                continue;
            }

            // Check collision with hero BEFORE moving
            if (projectile.CollidesWithPosition(state.Hero.Position))
            {
                projectile.RegisterHit(); // Sets DidHitPlayer = true, IsActive = false
                state.Hero.TakeDamage(projectile.Damage);
                state.SkillshotsHitThisTick++;
                state.DamageTakenThisTick += projectile.Damage;
                expiredProjectiles.Add(projectile);
                continue;
            }

            // Update position
            projectile.Update(DeltaTime);

            // Check if out of bounds after moving
            if (!projectile.IsInBounds || !projectile.IsActive)
            {
                // The Update method sets WasDodged = !DidHitPlayer
                if (projectile.WasDodged)
                {
                    state.SkillshotsDodgedThisTick++;
                }
                expiredProjectiles.Add(projectile);
            }
        }

        // Clean up expired projectiles
        foreach (var expired in expiredProjectiles)
        {
            state.Projectiles.Remove(expired);
        }
    }

    /// <summary>
    /// Check if a minion should spawn based on drill and timing.
    /// </summary>
    private bool ShouldSpawnMinion(GameState state)
    {
        // Spawn minions for these drills
        var minionDrills = new[] {
            DrillType.LastHit,
            DrillType.Positioning,
            DrillType.LastHitUnderPressure,
            DrillType.Combined,
            DrillType.None // Also spawn in "free practice" mode
        };

        if (!minionDrills.Contains(state.CurrentDrill))
        {
            return false;
        }

        // Don't spawn too many
        if (state.Minions.Count(m => m.IsAlive) >= 5)
        {
            return false;
        }

        return state.TimeSinceLastMinionSpawn >= state.DifficultySettings.MinionSpawnInterval;
    }

    /// <summary>
    /// Check if a skillshot should be fired based on drill and timing.
    /// </summary>
    private bool ShouldFireSkillshot(GameState state)
    {
        // Spawn skillshots for these drills
        var skillshotDrills = new[] {
            DrillType.DodgeSkillshot,
            DrillType.Positioning,
            DrillType.LastHitUnderPressure,
            DrillType.Combined
        };

        if (!skillshotDrills.Contains(state.CurrentDrill))
        {
            return false;
        }

        // Don't have too many projectiles
        if (state.Projectiles.Count(p => p.IsActive) >= 3)
        {
            return false;
        }

        return state.TimeSinceLastSkillshot >= state.DifficultySettings.SkillshotInterval;
    }

    public void Stop() => IsActive = false;
    public void Resume() => IsActive = true;

    /// <summary>
    /// Process Ability 1: Long-range attack (4 grid squares range, 15s cooldown)
    /// Prioritizes: 1) Last-hittable minions, 2) Enemies, 3) Other minions
    /// </summary>
    private void ProcessAbility1(GameState state)
    {
        if (!state.Hero.TryUseAbility1())
            return;

        const int ability1Range = 4;

        // Priority 1: Last-hittable minions
        var minionTarget = state.Minions
            .Where(m => m.IsAlive && m.IsEnemy)
            .Where(m => state.Hero.Position.ManhattanDistanceTo(m.Position) <= ability1Range)
            .Where(m => m.IsLastHittable(state.Hero.AttackDamage))
            .OrderBy(m => m.CurrentHealth)
            .FirstOrDefault();

        // Priority 2: Enemies in range
        Enemy? enemyTarget = null;
        if (minionTarget == null)
        {
            enemyTarget = state.Enemies
                .Where(e => e.IsAlive)
                .Where(e => state.Hero.Position.ManhattanDistanceTo(e.Position) <= ability1Range)
                .OrderBy(e => e.CurrentHealth)
                .FirstOrDefault();
        }

        // Priority 3: Any minion in range
        if (minionTarget == null && enemyTarget == null)
        {
            minionTarget = state.Minions
                .Where(m => m.IsAlive && m.IsEnemy)
                .Where(m => state.Hero.Position.ManhattanDistanceTo(m.Position) <= ability1Range)
                .OrderBy(m => m.CurrentHealth)
                .FirstOrDefault();
        }

        // Fire at target
        if (minionTarget != null)
        {
            var projectile = HeroProjectile.Create(
                state.Hero.Position,
                minionTarget.Position,
                state.Hero.AttackDamage,
                isAbility: true,
                targetId: minionTarget.Id
            );
            state.HeroProjectiles.Add(projectile);
            state.Ability1UsedThisTick = true;
        }
        else if (enemyTarget != null)
        {
            var projectile = HeroProjectile.Create(
                state.Hero.Position,
                enemyTarget.Position,
                state.Hero.AttackDamage,
                isAbility: true,
                targetId: enemyTarget.Id
            );
            state.HeroProjectiles.Add(projectile);
            state.Ability1UsedThisTick = true;
        }
    }

    /// <summary>
    /// Process Ability 2: Double dash (next movement is 2 squares, 20s cooldown)
    /// </summary>
    private void ProcessAbility2(GameState state)
    {
        if (!state.Hero.TryUseAbility2())
            return;

        // Enable double dash for next movement
        state.DoubleDashActive = true;
        state.Ability2UsedThisTick = true;
    }

    /// <summary>
    /// Update hero projectiles and apply damage when they hit targets (minions or enemies).
    /// </summary>
    private void UpdateHeroProjectiles(GameState state)
    {
        var expiredProjectiles = new List<HeroProjectile>();

        foreach (var projectile in state.HeroProjectiles)
        {
            if (!projectile.IsActive)
            {
                expiredProjectiles.Add(projectile);
                continue;
            }

            // Update position
            projectile.Update(DeltaTime);

            // Check if reached target
            if (projectile.DidHit || projectile.HasReachedTarget())
            {
                if (projectile.TargetId.HasValue)
                {
                    // Try to find target as minion first
                    var targetMinion = state.Minions.FirstOrDefault(m => m.Id == projectile.TargetId.Value);
                    if (targetMinion != null && targetMinion.IsAlive)
                    {
                        var wasLastHittable = targetMinion.IsLastHittable(projectile.Damage);
                        var wasAlive = targetMinion.IsAlive;
                        targetMinion.TakeDamage(projectile.Damage, isPlayerAttack: true);

                        if (wasAlive && !targetMinion.IsAlive)
                        {
                            state.MinionsKilledThisTick++;
                            if (wasLastHittable)
                            {
                                state.LastHitsThisTick++;
                            }
                        }
                    }
                    else
                    {
                        // Try to find target as enemy
                        var targetEnemy = state.Enemies.FirstOrDefault(e => e.Id == projectile.TargetId.Value);
                        if (targetEnemy != null && targetEnemy.IsAlive)
                        {
                            var wasAlive = targetEnemy.IsAlive;
                            targetEnemy.TakeDamage(projectile.Damage);

                            if (wasAlive && !targetEnemy.IsAlive)
                            {
                                state.EnemiesKilledThisTick++;
                            }
                        }
                    }
                }

                projectile.IsActive = false;
                expiredProjectiles.Add(projectile);
            }
        }

        // Clean up expired projectiles
        foreach (var expired in expiredProjectiles)
        {
            state.HeroProjectiles.Remove(expired);
        }
    }

    /// <summary>
    /// Update enemies: movement towards player, attacks
    /// </summary>
    private void UpdateEnemies(GameState state, TrainingSession session)
    {
        var deadEnemies = new List<Enemy>();

        foreach (var enemy in state.Enemies)
        {
            if (!enemy.IsAlive)
            {
                deadEnemies.Add(enemy);
                continue;
            }

            // Update timers
            enemy.Update(DeltaTime);

            // Check if in attack range and can attack
            if (enemy.IsInAttackRange(state.Hero.Position) && enemy.CanAttack)
            {
                enemy.TryAttack();

                if (enemy.Type == EnemyType.Ranged)
                {
                    // Fire projectile
                    var projectile = EnemyProjectile.Create(enemy, state.Hero.Position);
                    state.EnemyProjectiles.Add(projectile);
                }
                else
                {
                    // Melee: direct damage (only when on same position)
                    state.Hero.TakeDamage(enemy.AttackDamage);
                    state.DamageTakenThisTick += enemy.AttackDamage;
                }
            }

            // Always try to move if should chase (melee keeps chasing until on same square)
            if (enemy.ShouldChase(state.Hero.Position))
            {
                enemy.TryMoveTowards(state.Hero.Position, DeltaTime);
            }
        }

        // Clean up dead enemies
        foreach (var dead in deadEnemies)
        {
            state.Enemies.Remove(dead);
        }
    }

    /// <summary>
    /// Update enemy projectiles (ranged enemy attacks)
    /// </summary>
    private void UpdateEnemyProjectiles(GameState state)
    {
        var expiredProjectiles = new List<EnemyProjectile>();

        foreach (var projectile in state.EnemyProjectiles)
        {
            if (!projectile.IsActive)
            {
                expiredProjectiles.Add(projectile);
                continue;
            }

            // Check collision with hero BEFORE moving
            if (projectile.CollidesWithPosition(state.Hero.Position))
            {
                projectile.DidHit = true;
                projectile.IsActive = false;
                state.Hero.TakeDamage(projectile.Damage);
                state.DamageTakenThisTick += projectile.Damage;
                expiredProjectiles.Add(projectile);
                continue;
            }

            // Update position
            projectile.Update(DeltaTime);

            // Check if reached target or out of bounds
            if (projectile.HasReachedTarget())
            {
                // Missed (player moved)
                projectile.IsActive = false;
                expiredProjectiles.Add(projectile);
            }
        }

        // Clean up
        foreach (var expired in expiredProjectiles)
        {
            state.EnemyProjectiles.Remove(expired);
        }
    }

    /// <summary>
    /// Check if an enemy should spawn
    /// </summary>
    private bool ShouldSpawnEnemy(GameState state)
    {
        // Don't spawn too many enemies
        if (state.Enemies.Count(e => e.IsAlive) >= 2)
        {
            return false;
        }

        // Check interval with some randomness
        var baseInterval = state.DifficultySettings.EnemySpawnInterval;
        var randomFactor = 0.7 + (_random.NextDouble() * 0.6); // 0.7 to 1.3
        var actualInterval = baseInterval * randomFactor;

        return state.TimeSinceLastEnemySpawn >= actualInterval;
    }
}