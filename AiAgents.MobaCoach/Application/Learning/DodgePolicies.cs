using System.Text.Json;
using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Rules;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Application.Learning;

/// <summary>
/// Hand-written rule: step to the cell that stays safe the longest. Baseline for the learned
/// policy, and its fallback in situations never seen during training.
/// </summary>
public class HeuristicDodgePolicy : IDodgePolicy
{
    public string Name => "Heuristic";

    public DodgeMove Decide(GameState state)
    {
        var hero = state.Hero.Position;
        var best = DodgeMove.Stay;
        var bestTime = ThreatForecast.EarliestImpact(state, hero);
        if (bestTime > 2.0) return DodgeMove.Stay;

        foreach (var move in new[] { DodgeMove.Up, DodgeMove.Down, DodgeMove.Left, DodgeMove.Right })
        {
            if (!DodgeStateEncoder.IsLegal(hero, move)) continue;

            var (dx, dy) = move.ToStep();
            var time = ThreatForecast.EarliestImpact(state, new Position(hero.X + dx, hero.Y + dy));
            if (time > bestTime)
            {
                best = move;
                bestTime = time;
            }
        }

        return best;
    }

    public double Rate(GameState state, DodgeMove move)
    {
        var hero = state.Hero.Position;
        var (dx, dy) = move.ToStep();
        return ThreatForecast.EarliestImpact(state, new Position(hero.X + dx, hero.Y + dy));
    }
}

/// <summary>
/// The learned policy: a Q-table trained by AiAgents.MobaCoach.Training, playing the real game engine.
/// </summary>
public class QLearningDodgePolicy : IDodgePolicy
{
    private const string ResourceName = "dodge-policy.json";

    private readonly Dictionary<int, float[]> _table;
    private readonly HeuristicDodgePolicy _fallback = new();

    public QLearningDodgePolicy(Dictionary<int, float[]> table) => _table = table;

    public string Name => "Q-learning";

    public int KnownStates => _table.Count;

    public DodgeMove Decide(GameState state)
    {
        if (ThreatForecast.EarliestImpact(state, state.Hero.Position) > 2.0) return DodgeMove.Stay;

        return _table.TryGetValue(DodgeStateEncoder.Encode(state), out var values)
            ? BestMove(values, state.Hero.Position)
            : _fallback.Decide(state);
    }

    public double Rate(GameState state, DodgeMove move) =>
        _table.TryGetValue(DodgeStateEncoder.Encode(state), out var values)
            ? values[(int)move]
            : _fallback.Rate(state, move);

    public static DodgeMove BestMove(float[] values, Position hero)
    {
        var best = DodgeMove.Stay;
        for (var a = 1; a < values.Length; a++)
        {
            if (values[a] > values[(int)best] && DodgeStateEncoder.IsLegal(hero, (DodgeMove)a)) best = (DodgeMove)a;
        }
        return best;
    }

    /// <summary>
    /// Load the trained model shipped inside this library (null if it has not been trained yet)
    /// </summary>
    public static QLearningDodgePolicy? LoadEmbedded()
    {
        using var stream = typeof(QLearningDodgePolicy).Assembly.GetManifestResourceStream(ResourceName);
        if (stream == null) return null;

        var table = JsonSerializer.Deserialize<Dictionary<int, float[]>>(stream);
        return table is { Count: > 0 } ? new QLearningDodgePolicy(table) : null;
    }

    public void Save(string path) =>
        File.WriteAllText(path, JsonSerializer.Serialize(new SortedDictionary<int, float[]>(_table)));
}
