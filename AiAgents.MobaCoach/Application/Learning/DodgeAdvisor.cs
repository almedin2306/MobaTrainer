using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Rules;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Application.Learning;

/// <summary>
/// Turns the dodge policy into advice for a person. The policy reacts within 0.1 s, so for itself it often
/// prefers to wait. A person needs one early instruction that is enough on its own: go this way, this far.
/// </summary>
public static class DodgeAdvisor
{
    private const double SafeFor = 2.0;

    private static readonly DodgeMove[] Moves = { DodgeMove.Up, DodgeMove.Down, DodgeMove.Left, DodgeMove.Right };

    public static DodgeInstruction Advise(GameState state, IDodgePolicy policy)
    {
        var hero = state.Hero.Position;

        // Prefer one step; wide skillshots need two. The policy chooses between equally short ways out
        for (var steps = 1; steps <= 2; steps++)
        {
            var escapes = Moves.Where(m => IsSafe(state, hero, m, steps)).ToList();
            if (escapes.Count > 0) return ToInstruction(escapes.MaxBy(m => policy.Rate(state, m)), steps);
        }

        return ToInstruction(
            Moves.Where(m => DodgeStateEncoder.IsLegal(hero, m)).MaxBy(m => policy.Rate(state, m)), 1);
    }

    private static bool IsSafe(GameState state, Position hero, DodgeMove move, int steps)
    {
        var (dx, dy) = move.ToStep();
        var x = hero.X + dx * steps;
        var y = hero.Y + dy * steps;

        return x is >= 0 and < Position.GridWidth
               && y is >= 0 and < Position.GridHeight
               && ThreatForecast.EarliestImpact(state, new Position(x, y)) > SafeFor;
    }

    private static DodgeInstruction ToInstruction(DodgeMove move, int steps)
    {
        var (dx, dy) = move.ToStep();
        return new DodgeInstruction(CoachingRules.DirectionName(dx, dy), steps);
    }
}
