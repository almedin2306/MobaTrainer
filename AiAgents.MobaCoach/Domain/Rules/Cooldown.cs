namespace AiAgents.MobaCoach.Domain.Rules;

/// <summary>
/// Compares elapsed game time. Adding 0.1 s per tick gives 0.7999999 instead of 0.8,
/// so an exact comparison would make some cooldowns one tick too long.
/// </summary>
public static class Cooldown
{
    private const double Tolerance = 1e-6;

    public static bool IsOver(double elapsed, double cooldown) => elapsed >= cooldown - Tolerance;

    /// <summary>
    /// Count down to exactly zero
    /// </summary>
    public static double Reduce(double remaining, double deltaTime) =>
        remaining - deltaTime < Tolerance ? 0 : remaining - deltaTime;
}
