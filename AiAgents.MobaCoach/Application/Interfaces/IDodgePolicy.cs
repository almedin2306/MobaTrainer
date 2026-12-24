using AiAgents.MobaCoach.Domain.Entities;

namespace AiAgents.MobaCoach.Application.Interfaces;

public enum DodgeMove
{
    Stay = 0,
    Up = 1,
    Down = 2,
    Left = 3,
    Right = 4
}

public static class DodgeMoveExtensions
{
    public static (int Dx, int Dy) ToStep(this DodgeMove move) => move switch
    {
        DodgeMove.Up => (0, -1),
        DodgeMove.Down => (0, 1),
        DodgeMove.Left => (-1, 0),
        DodgeMove.Right => (1, 0),
        _ => (0, 0)
    };
}

/// <summary>
/// Decides which way to step to avoid incoming projectiles
/// </summary>
public interface IDodgePolicy
{
    string Name { get; }

    DodgeMove Decide(GameState state);

    /// <summary>
    /// How good a move is in this situation (higher is better, only comparable within one situation)
    /// </summary>
    double Rate(GameState state, DodgeMove move);
}
