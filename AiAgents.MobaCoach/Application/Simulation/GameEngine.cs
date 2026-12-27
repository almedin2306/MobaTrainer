using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Enums;
using AiAgents.MobaCoach.Domain.Rules;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Application.Simulation;

/// <summary>
/// The rules of the game: advances a GameState by one 100 ms tick.
/// Has no dependency on the web, the database or the clock, so the live game,
/// the tests and the reinforcement-learning trainer all run exactly the same code.
/// </summary>
public static class GameEngine
{
    public const double DeltaTime = 0.1;

    private const int Ability1Range = 4;
    private const int MaxMinions = 5;
    private const int MaxSkillshots = 3;

    public static void Step(GameState state, TrainingSession session)
    {
        state.ResetTickStats();
        state.Hero.UpdateCooldowns(DeltaTime);

        ProcessPlayerActions(state, session);
        MoveHero(state);
        if (state.Hero.Position.IsInSafeZone) state.Hero.Rest(DeltaTime);

        UpdateMinions(state);
        UpdateSkillshots(state);
        UpdateHeroProjectiles(state, session);
        UpdateEnemies(state);
        UpdateEnemyProjectiles(state);

        Spawn(state);
        UpdateStatistics(state, session);

        if (!state.Hero.IsAlive)
        {
            session.Deaths++;
            state.Hero.Initialize(new Position(1, 2));
            state.MoveTarget = null;
            state.DoubleDashActive = false;
        }
    }

    // ========== PLAYER ==========

    private static void ProcessPlayerActions(GameState state, TrainingSession session)
    {
        while (state.PendingActions.TryDequeue(out var action))
        {
            switch (action.Type)
            {
                case PlayerActionType.Move when action.Direction is { } d:
                    var p = state.Hero.Position;
                    state.MoveTarget = new Position(p.X + d.Dx, p.Y + d.Dy);
                    break;

                case PlayerActionType.Move:
                    state.MoveTarget = action.TargetPosition;
                    break;

                case PlayerActionType.Attack:
                    Attack(state, action);
                    break;

                case PlayerActionType.Ability1:
                    UseLongRangeAttack(state, session);
                    break;

                case PlayerActionType.Ability2:
                    if (state.Hero.TryUseAbility2())
                    {
                        state.DoubleDashActive = true;
                        state.Ability2UsedThisTick = true;
                        session.TotalAbilitiesUsed++;
                    }
                    break;
            }
        }
    }

    private static void MoveHero(GameState state)
    {
        if (state.MoveTarget is not { } target || !state.Hero.CanMove) return;

        var from = state.Hero.Position;
        var next = from.MoveTowards(target);

        if (state.DoubleDashActive && next != from)
        {
            // Two steps along the path. A target one cell away (every key press) is overshot on purpose
            if (next == target)
            {
                next = new Position(from.X + 2 * (next.X - from.X), from.Y + 2 * (next.Y - from.Y));
                state.MoveTarget = null;
            }
            else
            {
                next = next.MoveTowards(target);
            }

            state.DoubleDashActive = false;
        }

        if (next != from)
        {
            if (next.IsInDangerZone && !from.IsInDangerZone) state.DangerZoneEntries++;
            state.Hero.MoveTo(next);
        }

        if (next == target) state.MoveTarget = null;
    }

    private static void Attack(GameState state, PlayerAction action)
    {
        var hero = state.Hero;
        if (!hero.CanAttack) return;

        Minion? minion = null;
        Enemy? enemy = null;

        if (action.TargetId is { } id)
        {
            minion = state.Minions.FirstOrDefault(m => m.IsAlive && m.Id == id);
            enemy = state.Enemies.FirstOrDefault(e => e.IsAlive && e.Id == id);
        }
        else if (action.TargetPosition is { } cell)
        {
            minion = state.Minions.FirstOrDefault(m => m.IsAlive && m.Position == cell);
            enemy = state.Enemies.FirstOrDefault(e => e.IsAlive && e.Position == cell);
        }
        else
        {
            (minion, enemy) = FindTarget(state, hero.AttackRange);
        }

        var target = minion?.Position ?? enemy?.Position;
        if (target is not { } position || !hero.IsInAttackRange(position)) return;

        hero.TryAttack();
        Fire(state, position, (minion?.Id ?? enemy?.Id)!.Value, isAbility: false);
    }

    private static void UseLongRangeAttack(GameState state, TrainingSession session)
    {
        // Look for a target first: pressing Q with nothing in range must not burn a 15 s cooldown
        var (minion, enemy) = FindTarget(state, Ability1Range);
        var target = minion?.Position ?? enemy?.Position;

        if (target is not { } position || !state.Hero.TryUseAbility1()) return;

        Fire(state, position, (minion?.Id ?? enemy?.Id)!.Value, isAbility: true);
        state.Ability1UsedThisTick = true;
        session.TotalAbilitiesUsed++;
    }

    /// <summary>
    /// Target priority: minions ready to be last-hit, then enemies, then the weakest minion
    /// </summary>
    private static (Minion? Minion, Enemy? Enemy) FindTarget(GameState state, int range)
    {
        var hero = state.Hero;
        var minions = state.Minions
            .Where(m => m.IsAlive && m.IsEnemy && hero.Position.ManhattanDistanceTo(m.Position) <= range)
            .OrderBy(m => m.CurrentHealth)
            .ToList();

        var ready = minions.FirstOrDefault(m => m.IsLastHittable(hero.AttackDamage));
        if (ready != null) return (ready, null);

        var enemy = state.Enemies
            .Where(e => e.IsAlive && hero.Position.ManhattanDistanceTo(e.Position) <= range)
            .MinBy(e => e.CurrentHealth);
        if (enemy != null) return (null, enemy);

        return (minions.FirstOrDefault(), null);
    }

    private static void Fire(GameState state, Position target, Guid targetId, bool isAbility) =>
        state.HeroProjectiles.Add(HeroProjectile.Create(
            state.Hero.Position, target, state.Hero.AttackDamage, isAbility, targetId));

    // ========== WORLD ==========

    private static void UpdateMinions(GameState state)
    {
        foreach (var minion in state.Minions)
        {
            minion.Update(DeltaTime);
            minion.MoveTowards(new Position(0, minion.Position.Y), DeltaTime);

            // Killed by the allied wave, or walked past the player: a missed last-hit either way
            if (!minion.IsAlive || minion.Position.X <= 0)
            {
                minion.CurrentHealth = 0;
                state.MinionsKilledThisTick++;
                state.RecentLastHits.Add(false);
            }
        }

        state.Minions.RemoveAll(m => !m.IsAlive);
    }

    private static void UpdateSkillshots(GameState state)
    {
        foreach (var shot in state.Projectiles)
        {
            shot.Update(DeltaTime);

            if (shot.CollidesWithPosition(state.Hero.Position))
            {
                shot.RegisterHit();
                state.Hero.TakeDamage(shot.Damage);
                state.DamageTakenThisTick += shot.Damage;
                state.SkillshotsHitThisTick++;
                state.RecentDodges.Add(false);
            }
            else if (shot.WasDodged)
            {
                state.SkillshotsDodgedThisTick++;
                state.RecentDodges.Add(true);
            }
        }

        state.Projectiles.RemoveAll(p => !p.IsActive);
    }

    private static void UpdateHeroProjectiles(GameState state, TrainingSession session)
    {
        foreach (var shot in state.HeroProjectiles)
        {
            shot.Update(DeltaTime);
            if (!shot.HasReachedTarget()) continue;

            shot.IsActive = false;

            if (state.Minions.FirstOrDefault(m => m.Id == shot.TargetId && m.IsAlive) is { } minion)
            {
                shot.DidHit = true;
                minion.TakeDamage(shot.Damage, isPlayerAttack: true);

                // Dealing the killing blow is what earns the gold, whatever health the minion had
                if (!minion.IsAlive)
                {
                    state.MinionsKilledThisTick++;
                    state.LastHitsThisTick++;
                    state.RecentLastHits.Add(true);
                }
            }
            else if (state.Enemies.FirstOrDefault(e => e.Id == shot.TargetId && e.IsAlive) is { } enemy)
            {
                shot.DidHit = true;
                enemy.TakeDamage(shot.Damage);
                if (!enemy.IsAlive) state.EnemiesKilledThisTick++;
            }

            if (shot is { DidHit: true, IsAbilityShot: true }) session.AbilitiesHit++;
        }

        state.HeroProjectiles.RemoveAll(p => !p.IsActive);
        state.Minions.RemoveAll(m => !m.IsAlive);
        state.Enemies.RemoveAll(e => !e.IsAlive);
    }

    private static void UpdateEnemies(GameState state)
    {
        var hero = state.Hero;

        foreach (var enemy in state.Enemies)
        {
            enemy.Update(DeltaTime);

            if (enemy.IsInAttackRange(hero.Position) && enemy.TryAttack())
            {
                if (enemy.Type == EnemyType.Ranged)
                {
                    state.EnemyProjectiles.Add(EnemyProjectile.Create(enemy, hero.Position));
                }
                else
                {
                    hero.TakeDamage(enemy.AttackDamage);
                    state.DamageTakenThisTick += enemy.AttackDamage;
                }
            }

            if (enemy.ShouldChase(hero.Position)) enemy.TryMoveTowards(hero.Position, DeltaTime);
        }
    }

    private static void UpdateEnemyProjectiles(GameState state)
    {
        foreach (var shot in state.EnemyProjectiles)
        {
            shot.Update(DeltaTime);

            // Check the hit before "reached its target", otherwise the last step can never hit
            if (shot.CollidesWithPosition(state.Hero.Position))
            {
                shot.DidHit = true;
                shot.IsActive = false;
                state.Hero.TakeDamage(shot.Damage);
                state.DamageTakenThisTick += shot.Damage;
            }
            else if (shot.HasReachedTarget())
            {
                shot.IsActive = false;
            }
        }

        state.EnemyProjectiles.RemoveAll(p => !p.IsActive);
    }

    // ========== SPAWNING ==========

    private static void Spawn(GameState state)
    {
        var settings = state.DifficultySettings;

        state.TimeSinceLastMinionSpawn += DeltaTime;
        if (HasMinions(state.CurrentDrill)
            && state.Minions.Count < MaxMinions
            && Cooldown.IsOver(state.TimeSinceLastMinionSpawn, settings.MinionSpawnInterval))
        {
            state.SpawnMinion();
        }

        state.TimeSinceLastSkillshot += DeltaTime;
        if (HasSkillshots(state.CurrentDrill)
            && state.Projectiles.Count < MaxSkillshots
            && Cooldown.IsOver(state.TimeSinceLastSkillshot, settings.SkillshotInterval))
        {
            state.FireSkillshot();
        }

        if (!HasEnemies(state.CurrentDrill)) return;

        if (state.NextEnemySpawnInterval <= 0)
        {
            state.NextEnemySpawnInterval = settings.EnemySpawnInterval * (0.7 + state.Random.NextDouble() * 0.6);
        }

        state.TimeSinceLastEnemySpawn += DeltaTime;
        if (state.Enemies.Count < settings.EnemyCount
            && Cooldown.IsOver(state.TimeSinceLastEnemySpawn, state.NextEnemySpawnInterval))
        {
            state.SpawnEnemy();
            state.NextEnemySpawnInterval = 0;
        }
    }

    // Each drill isolates the skill it trains; Combined puts everything together
    private static bool HasMinions(DrillType drill) => drill != DrillType.DodgeSkillshot;

    private static bool HasSkillshots(DrillType drill) => drill is not (DrillType.LastHit or DrillType.None);

    private static bool HasEnemies(DrillType drill) =>
        drill is DrillType.Positioning or DrillType.Combined or DrillType.CooldownManagement;

    // ========== STATISTICS ==========

    private static void UpdateStatistics(GameState state, TrainingSession session)
    {
        state.GameTime += DeltaTime;
        state.TotalTicks++;
        if (state.Hero.Position.IsInSafeZone) state.SafeZoneTicks++;

        session.GameTimeSeconds = state.GameTime;
        session.TotalMinionDeaths += state.MinionsKilledThisTick;
        session.SuccessfulLastHits += state.LastHitsThisTick;
        session.SkillshotsDodged += state.SkillshotsDodgedThisTick;
        session.TotalDamageTaken += state.DamageTakenThisTick;
        session.EnemiesKilled += state.EnemiesKilledThisTick;

        // Count a skillshot once its outcome is known; one still in the air is not a failed dodge
        session.TotalSkillshotsFired += state.SkillshotsHitThisTick + state.SkillshotsDodgedThisTick;
    }
}
