using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Enums;

namespace AiAgents.MobaCoach.Application.Simulation;

/// <summary>
/// A bot that plays the game. Used for the "Watch AI" mode and for testing the coach
/// against players of different skill. It dodges with a dodge policy and farms with simple rules.
/// </summary>
public class SimulatedPlayer
{
    private readonly IDodgePolicy _dodge;
    private readonly double _skill;
    private readonly Random _random;

    /// <param name="skill">Chance (0-1) to act on any given tick; lower means slower reactions</param>
    public SimulatedPlayer(IDodgePolicy dodge, double skill = 1.0, Random? random = null)
    {
        _dodge = dodge;
        _skill = skill;
        _random = random ?? new Random();
    }

    public void Act(GameState state)
    {
        if (_random.NextDouble() >= _skill) return;

        var hero = state.Hero;

        if (hero.CanAttack && (state.GetLastHittableMinions().Any()
                               || state.Enemies.Any(e => hero.IsInAttackRange(e.Position))))
        {
            state.EnqueueAction(new PlayerAction { Type = PlayerActionType.Attack });
        }

        if (!hero.CanMove) return;

        var move = _dodge.Decide(state);
        if (move != DodgeMove.Stay)
        {
            state.EnqueueAction(new PlayerAction { Type = PlayerActionType.Move, Direction = move.ToStep() });
            return;
        }

        // Safe where we stand, so walk towards the next minion, unless a shot is about to land there
        var next = state.Minions.Where(m => m.IsAlive).MinBy(m => m.CurrentHealth);
        if (next == null || hero.Position.ManhattanDistanceTo(next.Position) <= 1) return;

        var step = hero.Position.MoveTowards(next.Position);
        if (Domain.Rules.ThreatForecast.EarliestImpact(state, step) > 1.0
            && !state.Enemies.Any(e => e.Position.ManhattanDistanceTo(step) <= 1))
        {
            state.EnqueueAction(new PlayerAction { Type = PlayerActionType.Move, TargetPosition = step });
        }
    }
}
