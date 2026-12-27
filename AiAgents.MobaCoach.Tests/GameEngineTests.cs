using AiAgents.MobaCoach.Application.Simulation;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Enums;
using AiAgents.MobaCoach.Domain.Rules;
using AiAgents.MobaCoach.Domain.ValueObjects;
using Xunit;

namespace AiAgents.MobaCoach.Tests;

public class GameEngineTests
{
    private readonly TrainingSession _session = new();
    private readonly GameState _state = GameState.CreateNew(Guid.NewGuid(), random: new Random(1));

    public GameEngineTests()
    {
        // Nothing spawns unless a test asks for it
        _state.CurrentDrill = DrillType.LastHit;
        _state.TimeSinceLastMinionSpawn = -1000;
    }

    private void Run(int ticks)
    {
        for (var i = 0; i < ticks; i++) GameEngine.Step(_state, _session);
    }

    private void Do(PlayerActionType type) => _state.EnqueueAction(new PlayerAction { Type = type });

    private Minion AddMinion(int x, int y, int health)
    {
        var minion = Minion.CreateEnemy(new Position(x, y));
        minion.CurrentHealth = health;
        _state.Minions.Add(minion);
        return minion;
    }

    [Fact]
    public void Minion_moves_and_loses_health_at_the_configured_rate()
    {
        var minion = AddMinion(8, 0, 100);
        Run(40); // 4 seconds
        Assert.Equal(6, minion.Position.X);
        Assert.Equal(40, minion.CurrentHealth);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(50)] // Above the "glow" threshold, but one hit still kills it
    public void Killing_blow_counts_as_last_hit(int health)
    {
        AddMinion(2, 2, health);
        Do(PlayerActionType.Attack);
        Run(3);
        Assert.Equal((1, 1), (_session.SuccessfulLastHits, _session.TotalMinionDeaths));
    }

    [Fact]
    public void Minion_that_dies_by_itself_is_a_missed_last_hit()
    {
        AddMinion(8, 0, 10);
        Run(10);
        Assert.Equal((0, 1), (_session.SuccessfulLastHits, _session.TotalMinionDeaths));
    }

    [Fact]
    public void Minion_that_walks_past_is_a_missed_last_hit()
    {
        AddMinion(1, 0, 100);
        Run(25);
        Assert.Empty(_state.Minions);
        Assert.Equal((0, 1), (_session.SuccessfulLastHits, _session.TotalMinionDeaths));
    }

    [Fact]
    public void Skillshot_counts_only_after_it_is_resolved()
    {
        _state.FireSkillshot();
        Run(1);
        Assert.Equal(0, _session.TotalSkillshotsFired);

        Run(60);
        Assert.Equal((1, 0), (_session.TotalSkillshotsFired, _session.SkillshotsDodged));
        Assert.Equal(50, _session.TotalDamageTaken);
    }

    [Theory]
    [InlineData(3, 2)] // Two cells away in a line: never hit in the first version
    [InlineData(2, 3)]
    [InlineData(2, 2)]
    [InlineData(1, 4)]
    public void Ranged_enemy_hits_a_hero_that_stands_still(int x, int y)
    {
        _state.EnemyProjectiles.Add(EnemyProjectile.Create(Enemy.CreateRanged(new Position(x, y)), new Position(1, 2)));
        Run(10);
        Assert.Equal(30, _session.TotalDamageTaken);
    }

    [Fact]
    public void Hero_walks_to_a_clicked_cell_at_limited_speed()
    {
        _state.EnqueueAction(new PlayerAction { Type = PlayerActionType.Move, TargetPosition = new Position(5, 2) });
        Run(3);
        Assert.InRange(_state.Hero.Position.X, 2, 3);
        Run(10);
        Assert.Equal(new Position(5, 2), _state.Hero.Position);
    }

    [Fact]
    public void Many_key_presses_do_not_teleport_the_hero()
    {
        for (var i = 0; i < 15; i++)
            _state.EnqueueAction(new PlayerAction { Type = PlayerActionType.Move, Direction = (1, 0) });
        Run(1);
        Assert.Equal(2, _state.Hero.Position.X);
    }

    [Fact]
    public void Dash_moves_two_cells_once()
    {
        Do(PlayerActionType.Ability2);
        _state.EnqueueAction(new PlayerAction { Type = PlayerActionType.Move, Direction = (1, 0) });
        Run(1);
        Assert.Equal(3, _state.Hero.Position.X);
        Assert.False(_state.DoubleDashActive);
        Assert.Equal(1, _session.TotalAbilitiesUsed);
    }

    [Fact]
    public void Long_range_attack_without_a_target_keeps_its_cooldown()
    {
        Do(PlayerActionType.Ability1);
        Run(1);
        Assert.True(_state.Hero.CanUseAbility1);
    }

    [Fact]
    public void Difficulty_changes_hero_damage_and_starts_measuring_again()
    {
        _state.RecentDodges.Add(true);
        _state.ApplyDifficulty(DifficultyLevel.Master);
        Assert.Equal(60, _state.Hero.AttackDamage);
        Assert.Equal(0, _state.RecentDodges.Count);
    }

    [Fact]
    public void Forecast_agrees_with_what_really_happens()
    {
        var random = new Random(3);
        var disagreements = 0;
        var compared = 0;

        for (var i = 0; i < 5000; i++)
        {
            var from = new Position(9, random.Next(5));
            var target = new Position(random.Next(9), random.Next(5));
            var speed = 2 + random.Next(7);
            var width = 1 + random.Next(3) * 0.5;
            var shot = Projectile.CreateAimedAt(from, target, speed, width);
            var cell = new Position(random.Next(9), random.Next(5));

            bool Predict(double w, double window) =>
                ThreatForecast.TimeToImpact(Projectile.CreateAimedAt(from, target, speed, w), cell) <= window;

            // Skip shots that only touch the very edge of the hitbox: rounding decides those
            var predicted = Predict(width, 1.5);
            if (Predict(width - 0.04, 1.48) != Predict(width + 0.04, 1.52)) continue;
            compared++;

            var really = false;
            for (var t = 0; t <= 150 && !really; t++) // Fine steps, so the comparison is not about tick size
            {
                really = shot.CollidesWithPosition(cell);
                shot.Update(0.01);
            }

            if (predicted != really) disagreements++;
        }

        Assert.True(compared > 4000);
        Assert.Equal(0, disagreements);
    }

    [Fact]
    public void Attack_is_ready_again_after_exactly_its_cooldown()
    {
        Assert.True(_state.Hero.TryAttack());
        Run(7);
        Assert.False(_state.Hero.CanAttack);
        Run(1); // 0.8 s
        Assert.True(_state.Hero.CanAttack);
    }

    [Fact]
    public void Abilities_are_ready_again_after_exactly_their_cooldown()
    {
        _state.Hero.TryUseAbility1();
        _state.Hero.TryUseAbility2();
        Run(149);
        Assert.False(_state.Hero.CanUseAbility1);
        Run(1); // 15 s
        Assert.True(_state.Hero.CanUseAbility1);
        Run(49);
        Assert.False(_state.Hero.CanUseAbility2);
        Run(1); // 20 s
        Assert.True(_state.Hero.CanUseAbility2);
    }

    [Theory]
    [InlineData(1, 60, true)]
    [InlineData(1, 30, false)] // Only after 4 s without being hit
    [InlineData(4, 60, false)]
    public void Health_recovers_only_in_the_safe_zone(int x, int ticks, bool recovers)
    {
        _state.Hero.MoveTo(new Position(x, 2));
        _state.Hero.TakeDamage(300);
        Run(ticks);
        Assert.Equal(recovers, _state.Hero.CurrentHealth > 200);
        Run(400);
        Assert.InRange(_state.Hero.CurrentHealth, 200, _state.Hero.MaxHealth);
    }

    [Fact]
    public void Dash_towards_a_far_click_goes_on_walking()
    {
        Do(PlayerActionType.Ability2);
        _state.EnqueueAction(new PlayerAction { Type = PlayerActionType.Move, TargetPosition = new Position(6, 2) });
        Run(1);
        Assert.Equal(3, _state.Hero.Position.X);
        Run(10);
        Assert.Equal(new Position(6, 2), _state.Hero.Position);
    }

    [Fact]
    public void Dash_around_a_corner_does_not_overshoot()
    {
        Do(PlayerActionType.Ability2);
        _state.EnqueueAction(new PlayerAction { Type = PlayerActionType.Move, TargetPosition = new Position(2, 3) });
        Run(5);
        Assert.Equal(new Position(2, 3), _state.Hero.Position);
    }
}
