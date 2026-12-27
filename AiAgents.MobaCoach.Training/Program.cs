using System.Diagnostics;
using System.Globalization;
using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Application.Learning;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Enums;
using AiAgents.MobaCoach.Domain.ValueObjects;
using AiAgents.MobaCoach.Training;

// dotnet run -c Release -- train [output.json] [decisions] [seed]   Train a new policy, then compare it
// dotnet run -c Release                                             Compare the shipped policy with the baselines

CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;

QLearningDodgePolicy? learned;

if (args.FirstOrDefault() == "train")
{
    var output = args.ElementAtOrDefault(1) ?? "dodge-policy.json";
    var decisions = int.Parse(args.ElementAtOrDefault(2) ?? "1500000");
    var seed = int.Parse(args.ElementAtOrDefault(3) ?? "42");

    Console.WriteLine($"Training on {decisions:N0} decisions...");
    var watch = Stopwatch.StartNew();
    learned = new QLearningDodgePolicy(new DodgeTrainer(seed).Train(decisions));
    learned.Save(output);
    Console.WriteLine($"Done in {watch.Elapsed.TotalSeconds:F0}s, {learned.KnownStates} situations learned -> {Path.GetFullPath(output)}");
}
else
{
    learned = QLearningDodgePolicy.LoadEmbedded();
    if (learned == null) Console.WriteLine("No trained policy found. Run with \"train\" first.");
}

var policies = new List<IDodgePolicy> { new StandStill(), new RandomMoves(), new OriginalRule(), new HeuristicDodgePolicy() };
if (learned != null) policies.Add(learned);

Console.WriteLine($"\nDodge rate on games never used in training ({Evaluation.SkillshotsPerLevel} skillshots per cell):\n");
Console.WriteLine($"{"",-18}" + string.Concat(Enum.GetNames<DifficultyLevel>().Select(n => $"{n,14}")));

// Every policy plays the same seeds, each game is independent, so they can run side by side
var rows = policies.AsParallel().AsOrdered()
    .Select(p => (p.Name, Rates: Enum.GetValues<DifficultyLevel>().Select(l => Evaluation.DodgeRate(p, l)).ToList()));

foreach (var (name, rates) in rows)
{
    Console.WriteLine($"{name,-18}" + string.Concat(rates.Select(r => $"{r,13:F1}%")));
}

namespace AiAgents.MobaCoach.Training
{
    public static class Evaluation
    {
        public const int SkillshotsPerLevel = 3000;

        public static double DodgeRate(IDodgePolicy policy, DifficultyLevel level)
        {
            var (state, session) = DodgeTrainer.NewGame(level, seed: 1_000_000 + (int)level);
            while (session.TotalSkillshotsFired < SkillshotsPerLevel)
            {
                DodgeTrainer.Play(state, session, policy.Decide(state));
            }
            return session.DodgePercentage;
        }
    }

    public class StandStill : IDodgePolicy
    {
        public string Name => "Stand still";
        public DodgeMove Decide(GameState state) => DodgeMove.Stay;
        public double Rate(GameState state, DodgeMove move) => move == DodgeMove.Stay ? 1 : 0;
    }

    public class RandomMoves : IDodgePolicy
    {
        private readonly Random _random = new(7);
        public string Name => "Random";
        public DodgeMove Decide(GameState state) => (DodgeMove)_random.Next(5);
        public double Rate(GameState state, DodgeMove move) => _random.NextDouble();
    }

    /// <summary>
    /// The direction rule from the first version of the project (FindSafestMoveDirection), kept for comparison:
    /// maximise the distance to all projectiles, with a bonus for the safe zone.
    /// It is only asked when a hit is really coming.
    /// </summary>
    public class OriginalRule : IDodgePolicy
    {
        public string Name => "Original rule";

        public DodgeMove Decide(GameState state)
        {
            if (!state.GetThreateningProjectiles().Any()) return DodgeMove.Stay;

            var hero = state.Hero.Position;
            return new[] { DodgeMove.Left, DodgeMove.Right, DodgeMove.Up, DodgeMove.Down }
                .Where(m => DodgeStateEncoder.IsLegal(hero, m))
                .MaxBy(m => Rate(state, m));
        }

        public double Rate(GameState state, DodgeMove move)
        {
            var (dx, dy) = move.ToStep();
            var cell = new Position(state.Hero.Position.X + dx, state.Hero.Position.Y + dy);
            return state.Projectiles.Sum(p => cell.EuclideanDistanceTo(p.GridPosition)) + (cell.IsInSafeZone ? 5 : 0);
        }
    }
}
