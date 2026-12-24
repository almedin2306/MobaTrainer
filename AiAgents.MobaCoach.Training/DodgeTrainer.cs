using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Application.Learning;
using AiAgents.MobaCoach.Application.Simulation;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Enums;

namespace AiAgents.MobaCoach.Training;

/// <summary>
/// Trains the dodge policy with tabular Q-learning. The agent plays the real game engine,
/// so there is no separate training simulation that could drift away from the game.
/// </summary>
public class DodgeTrainer
{
    private const double Discount = 0.95;
    private const double HitPenalty = -10.0;
    private const double MoveCost = -0.05; // Do not run around without a reason
    private const double FinalExploration = 0.05;

    private readonly Random _random;
    private readonly Dictionary<int, float[]> _table = new();
    private readonly Dictionary<int, int[]> _visits = new();

    public DodgeTrainer(int seed) => _random = new Random(seed);

    public Dictionary<int, float[]> Train(int decisions)
    {
        var levels = Enum.GetValues<DifficultyLevel>();
        var made = 0;

        while (made < decisions)
        {
            // Practise every difficulty equally often
            var (state, session) = NewGame(levels[made / 500 % levels.Length], _random.Next());

            for (var i = 0; i < 500; i++, made++)
            {
                var exploration = Math.Max(FinalExploration, 1.0 - 1.5 * made / decisions);
                var code = DodgeStateEncoder.Encode(state);
                var move = Choose(code, state, exploration);

                var reward = move == DodgeMove.Stay ? 0 : MoveCost;
                if (Play(state, session, move)) reward += HitPenalty;

                Update(code, move, reward, state);
            }
        }

        return _table;
    }

    /// <summary>
    /// Apply one move and run the game until the hero can move again. Returns true when hit.
    /// </summary>
    public static bool Play(GameState state, TrainingSession session, DodgeMove move)
    {
        if (move != DodgeMove.Stay)
        {
            state.EnqueueAction(new PlayerAction { Type = PlayerActionType.Move, Direction = move.ToStep() });
        }

        var wasHit = false;
        do
        {
            GameEngine.Step(state, session);
            wasHit |= state.SkillshotsHitThisTick > 0;
            state.Hero.CurrentHealth = state.Hero.MaxHealth; // Dying would only reset the position
        }
        while (!state.Hero.CanMove);

        return wasHit;
    }

    public static (GameState, TrainingSession) NewGame(DifficultyLevel level, int seed)
    {
        var random = new Random(seed);
        var state = GameState.CreateNew(Guid.NewGuid(), level, random);
        state.CurrentDrill = DrillType.DodgeSkillshot;
        state.Hero.MoveTo(new(random.Next(0, 8), random.Next(0, 5))); // Learn from all over the lane
        return (state, new TrainingSession());
    }

    private DodgeMove Choose(int code, GameState state, double exploration)
    {
        var hero = state.Hero.Position;
        if (_random.NextDouble() >= exploration && _table.TryGetValue(code, out var values))
        {
            return QLearningDodgePolicy.BestMove(values, hero);
        }

        DodgeMove move;
        do move = (DodgeMove)_random.Next(DodgeStateEncoder.ActionCount);
        while (!DodgeStateEncoder.IsLegal(hero, move));
        return move;
    }

    private void Update(int code, DodgeMove move, double reward, GameState next)
    {
        if (!_table.TryGetValue(code, out var values))
        {
            _table[code] = values = new float[DodgeStateEncoder.ActionCount];
            _visits[code] = new int[DodgeStateEncoder.ActionCount];
        }

        var future = 0f;
        if (_table.TryGetValue(DodgeStateEncoder.Encode(next), out var nextValues))
        {
            future = nextValues[(int)QLearningDodgePolicy.BestMove(nextValues, next.Hero.Position)];
        }

        // The learning rate shrinks with experience so that the values settle
        var a = (int)move;
        var rate = Math.Max(0.01, 1.0 / (1 + 0.1 * _visits[code][a]++));
        values[a] += (float)(rate * (reward + Discount * future - values[a]));
    }
}
