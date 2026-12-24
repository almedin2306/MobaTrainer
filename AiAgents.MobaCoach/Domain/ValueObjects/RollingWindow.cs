namespace AiAgents.MobaCoach.Domain.ValueObjects;

/// <summary>
/// Remembers the last N yes/no outcomes. Lifetime averages barely move after a few minutes,
/// so the coach looks at recent outcomes to see how the player is doing now.
/// </summary>
public class RollingWindow
{
    private readonly int _capacity;
    private readonly Queue<bool> _outcomes = new();

    public RollingWindow(int capacity) => _capacity = capacity;

    public int Count => _outcomes.Count;

    /// <summary>
    /// Share of successful outcomes, 0-100 (0 when empty)
    /// </summary>
    public double Percentage => _outcomes.Count == 0
        ? 0
        : _outcomes.Count(o => o) * 100.0 / _outcomes.Count;

    public void Add(bool success)
    {
        _outcomes.Enqueue(success);
        if (_outcomes.Count > _capacity) _outcomes.Dequeue();
    }

    public void Clear() => _outcomes.Clear();
}
