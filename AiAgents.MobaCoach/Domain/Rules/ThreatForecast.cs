using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Domain.Rules;

/// <summary>
/// Predicts when projectiles will reach a cell, using the same hitboxes as the game itself.
/// </summary>
public static class ThreatForecast
{
    /// <summary>
    /// Seconds until a skillshot covers the cell (infinity = it never will)
    /// </summary>
    public static double TimeToImpact(Projectile p, Position cell) =>
        p.IsActive
            ? TimeToImpact(p.X, p.Y, p.VelocityX, p.VelocityY, p.Width / 2.0, cell)
            : double.PositiveInfinity;

    /// <summary>
    /// Seconds until a ranged enemy's shot covers the cell. These shots end at their target.
    /// </summary>
    public static double TimeToImpact(EnemyProjectile p, Position cell)
    {
        if (!p.IsActive) return double.PositiveInfinity;

        var time = TimeToImpact(p.X, p.Y, p.VelocityX, p.VelocityY, EnemyProjectile.HitRadius, cell);
        var speed = Math.Sqrt(p.VelocityX * p.VelocityX + p.VelocityY * p.VelocityY);
        var remaining = Math.Max(0, p.InitialDistanceToTarget - p.DistanceTraveled) / speed;

        return time <= remaining ? time : double.PositiveInfinity;
    }

    /// <summary>
    /// Seconds until the first projectile of any kind covers the cell
    /// </summary>
    public static double EarliestImpact(GameState state, Position cell)
    {
        var earliest = double.PositiveInfinity;
        foreach (var p in state.Projectiles) earliest = Math.Min(earliest, TimeToImpact(p, cell));
        foreach (var p in state.EnemyProjectiles) earliest = Math.Min(earliest, TimeToImpact(p, cell));
        return earliest;
    }

    /// <summary>
    /// The projectile hits while it is within "reach" of the cell on both axes at once,
    /// so intersect the time interval of each axis.
    /// </summary>
    private static double TimeToImpact(double x, double y, double vx, double vy, double reach, Position cell)
    {
        var (xEnter, xExit) = AxisInterval(cell.X - x, vx, reach);
        var (yEnter, yExit) = AxisInterval(cell.Y - y, vy, reach);

        var enter = Math.Max(0, Math.Max(xEnter, yEnter));
        var exit = Math.Min(xExit, yExit);

        return enter <= exit ? enter : double.PositiveInfinity;
    }

    private static (double Enter, double Exit) AxisInterval(double distance, double velocity, double reach)
    {
        if (Math.Abs(velocity) < 1e-9)
        {
            return Math.Abs(distance) <= reach
                ? (double.NegativeInfinity, double.PositiveInfinity)
                : (double.PositiveInfinity, double.NegativeInfinity);
        }

        var a = (distance - reach) / velocity;
        var b = (distance + reach) / velocity;
        return a < b ? (a, b) : (b, a);
    }
}
