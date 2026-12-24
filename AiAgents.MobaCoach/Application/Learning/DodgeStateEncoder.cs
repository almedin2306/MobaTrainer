using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Rules;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Application.Learning;

/// <summary>
/// Compresses the game into the small set of situations the Q-table learns about.
/// For the current cell and its four neighbours: how soon does something hit it?
/// Plus: is it safer two cells up or two cells down (needed to escape wide skillshots).
/// </summary>
public static class DodgeStateEncoder
{
    public const int ActionCount = 5;

    private const int Wall = 4;

    public static int Encode(GameState state)
    {
        var hero = state.Hero.Position;
        var code = 0;

        for (var action = 0; action < ActionCount; action++)
        {
            code = code * 5 + Danger(state, hero, ((DodgeMove)action).ToStep());
        }

        var up = Danger(state, hero, (0, -2));
        var down = Danger(state, hero, (0, 2));
        return code * 3 + (up < down ? 1 : up > down ? 2 : 0);
    }

    public static bool IsLegal(Position hero, DodgeMove move)
    {
        var (dx, dy) = move.ToStep();
        return IsOnGrid(hero.X + dx, hero.Y + dy);
    }

    private static int Danger(GameState state, Position hero, (int Dx, int Dy) step)
    {
        var x = hero.X + step.Dx;
        var y = hero.Y + step.Dy;
        if (!IsOnGrid(x, y)) return Wall;

        return ThreatForecast.EarliestImpact(state, new Position(x, y)) switch
        {
            < 0.4 => 3,
            < 0.8 => 2,
            < 2.0 => 1,
            _ => 0
        };
    }

    private static bool IsOnGrid(int x, int y) =>
        x >= 0 && x < Position.GridWidth && y >= 0 && y < Position.GridHeight;
}
