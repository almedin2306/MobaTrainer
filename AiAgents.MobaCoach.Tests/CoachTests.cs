using AiAgents.MobaCoach.Application.Agents;
using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Application.Learning;
using AiAgents.MobaCoach.Application.Runners;
using AiAgents.MobaCoach.Application.Sessions;
using AiAgents.MobaCoach.Application.Simulation;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Enums;
using AiAgents.MobaCoach.Domain.Rules;
using AiAgents.MobaCoach.Domain.ValueObjects;
using AiAgents.MobaCoach.Training;
using Xunit;
using Xunit.Abstractions;

namespace AiAgents.MobaCoach.Tests;

public class MemoryAdviceStore : IAdviceStatsStore
{
    private readonly Dictionary<(string, string), AdviceEffectiveness> _rows = new();

    public Task<List<AdviceEffectiveness>> LoadAsync(string playerId, CancellationToken ct) =>
        Task.FromResult(_rows.Values.Where(r => r.PlayerId == playerId).Select(Copy).ToList());

    public Task AddAsync(IReadOnlyCollection<AdviceEffectiveness> observations, CancellationToken ct)
    {
        foreach (var o in observations)
        {
            if (!_rows.TryGetValue((o.PlayerId, o.AdviceKey), out var row)) _rows[(o.PlayerId, o.AdviceKey)] = Copy(o);
            else (row.TimesGiven, row.TimesEffective) = (row.TimesGiven + o.TimesGiven, row.TimesEffective + o.TimesEffective);
        }
        return Task.CompletedTask;
    }

    public Task ClearAsync(string playerId, CancellationToken ct) => Task.CompletedTask;

    private static AdviceEffectiveness Copy(AdviceEffectiveness a) => new()
        { PlayerId = a.PlayerId, AdviceKey = a.AdviceKey, TimesGiven = a.TimesGiven, TimesEffective = a.TimesEffective };
}

public class CoachTests
{
    private readonly ITestOutputHelper _output;

    public CoachTests(ITestOutputHelper output) => _output = output;

    private static GameMetrics Metrics(double lastHit, double dodge, int samples = 10, double positioning = 60) => new()
    {
        RecentMinions = samples, RecentLastHitPercentage = lastHit,
        RecentSkillshots = samples, RecentDodgePercentage = dodge,
        PositioningScore = positioning, CurrentHealthPercentage = 100, GameTimeSeconds = 60
    };

    private static async Task<AdviceLearner> Learner(string key, int effective, int ineffective)
    {
        var learner = new AdviceLearner("p", new MemoryAdviceStore());
        for (var i = 0; i < effective + ineffective; i++)
            await learner.LearnFromExperienceAsync(new AdviceOutcome(key, i < effective), default);
        return learner;
    }

    // ========== RULES ==========

    [Theory]
    [InlineData(90, 30, DrillType.DodgeSkillshot)]
    [InlineData(40, 90, DrillType.LastHit)]
    [InlineData(65, 60, DrillType.LastHitUnderPressure)]
    [InlineData(80, 80, DrillType.Combined)]
    public void Drill_targets_the_weakness(double lastHit, double dodge, DrillType expected) =>
        Assert.Equal(expected, CoachingRules.SelectDrill(Metrics(lastHit, dodge), DrillType.Positioning, 0, timeInDrill: 60));

    [Theory]
    [InlineData(45, DrillType.LastHit)]
    [InlineData(60, DrillType.DodgeSkillshot)]
    public void Drill_is_kept_for_a_minute(double timeInDrill, DrillType expected) =>
        Assert.Equal(expected, CoachingRules.SelectDrill(Metrics(90, 30), DrillType.LastHit, 3, timeInDrill));

    [Fact]
    public void Difficulty_rises_after_exactly_two_good_evaluations()
    {
        var agent = new DifficultyAgent();
        var first = agent.EvaluateDifficulty(Metrics(80, 80), DifficultyLevel.Beginner, 0.75, new(0, 0, 2), 30);
        var second = agent.EvaluateDifficulty(Metrics(80, 80), DifficultyLevel.Beginner, 0.75, new(first.GoodStreak, 0, 2), 45);
        Assert.Equal((0, 1), (first.Direction, first.GoodStreak));
        Assert.Equal((1, 0), (second.Direction, second.GoodStreak));
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 4)]
    [InlineData(2, 6)]
    [InlineData(9, 6)] // Never impossible
    public void Level_that_was_too_hard_needs_more_proof(int timesTooHard, int expected)
    {
        var required = CoachingRules.RequiredStreak(timesTooHard);
        int Direction(int previousStreak) => new DifficultyAgent().EvaluateDifficulty(
            Metrics(80, 80), DifficultyLevel.Beginner, 0.75, new(previousStreak, 0, required), 300).Direction;

        Assert.Equal(expected, required);
        Assert.Equal((0, 1), (Direction(expected - 2), Direction(expected - 1)));
    }

    [Fact]
    public void Level_drops_after_two_bad_evaluations_not_after_one()
    {
        var agent = new DifficultyAgent();
        var first = agent.EvaluateDifficulty(Metrics(30, 30), DifficultyLevel.Advanced, 0.65, new(1, 0, 2), 60);
        var second = agent.EvaluateDifficulty(Metrics(30, 30), DifficultyLevel.Advanced, 0.65, new(0, first.BadStreak, 2), 75);
        Assert.Equal((0, 1), (first.Direction, first.BadStreak));
        Assert.Equal((-1, 0), (second.Direction, second.BadStreak));
    }

    [Fact]
    public void A_good_skill_does_not_hide_a_bad_one() =>
        Assert.Equal(-1, new DifficultyAgent()
            .EvaluateDifficulty(Metrics(100, 30), DifficultyLevel.Advanced, 0.65, new(1, 1, 2), 60).Direction);

    [Fact]
    public void No_decision_without_data() =>
        Assert.Equal(0, new DifficultyAgent()
            .EvaluateDifficulty(Metrics(0, 0, samples: 4), DifficultyLevel.Advanced, 0.65, new(0, 1, 2), 60).Direction);

    [Fact]
    public void Fleeing_from_a_melee_enemy_does_not_lead_into_a_skillshot()
    {
        var state = GameState.CreateNew(Guid.NewGuid());
        state.Hero.MoveTo(new Position(3, 2));
        state.Enemies.Add(Enemy.CreateMelee(new Position(4, 2)));
        state.Projectiles.Add(new Projectile { X = 2, Y = 0, VelocityY = 3 }); // Falls down the column on the left

        var advice = CoachingRules.GetAdviceCandidates(Metrics(80, 80), state, new DodgeInstruction("up", 1));

        Assert.DoesNotContain("left", advice.Single(a => a.Key == "FleeFromMelee").Text);
    }

    // ========== LEARNING ==========

    /// <summary>
    /// Two pieces of advice of equal priority fit this situation: last-hit now, or attack the ranged enemy
    /// </summary>
    private static GameState TwoOptions()
    {
        var state = GameState.CreateNew(Guid.NewGuid());
        var minion = Minion.CreateEnemy(new Position(2, 2));
        minion.CurrentHealth = 20;
        state.Minions.Add(minion);
        state.Enemies.Add(Enemy.CreateRanged(new Position(3, 2)));
        return state;
    }

    [Fact]
    public async Task Coach_prefers_advice_that_worked_before()
    {
        var coach = () => new CoachingAgent(new HeuristicDodgePolicy());

        var naive = coach().ProvideAdvice(Metrics(80, 80), TwoOptions(), await Learner("x", 0, 0));
        var taught = coach().ProvideAdvice(Metrics(80, 80), TwoOptions(), await Learner("LastHitNow", 0, 8));

        Assert.Equal("LastHitNow", naive!.AdviceKey);
        Assert.Equal("AttackRangedEnemy", taught!.AdviceKey);
    }

    [Fact]
    public async Task Learning_never_silences_a_warning_about_danger()
    {
        var state = TwoOptions();
        state.Projectiles.Add(Projectile.CreateAimedAt(new Position(4, 2), state.Hero.Position, 5));
        var learner = await Learner("DodgeSkillshot", 0, 50);

        var advice = new CoachingAgent(new HeuristicDodgePolicy()).ProvideAdvice(Metrics(80, 80), state, learner);

        Assert.Equal(AdvicePriority.Urgent, advice!.Priority);
    }

    [Fact]
    public async Task What_was_learned_survives_the_session()
    {
        var store = new MemoryAdviceStore();
        var first = new AdviceLearner("p", store);
        for (var i = 0; i < 4; i++) await first.LearnFromExperienceAsync(new AdviceOutcome("LastHitNow", true), default);
        await first.SaveStateAsync(default);
        await first.SaveStateAsync(default); // Saving twice must not count twice

        var second = new AdviceLearner("p", store);
        await second.LoadStateAsync(default);

        Assert.Equal(4, second.ExperienceCount);
        Assert.Equal(5.0 / 6, second.GetEffectiveness("LastHitNow"), 3);
    }

    /// <summary>
    /// A person who only does what the coach says, after a human reaction time.
    /// Not tested on Master: a skillshot arrives in 0.75 s there, before anyone can read and follow advice.
    /// </summary>
    [Theory]
    [InlineData(DifficultyLevel.Beginner)]
    [InlineData(DifficultyLevel.Intermediate)]
    [InlineData(DifficultyLevel.Advanced)]
    [InlineData(DifficultyLevel.Expert)]
    public async Task Obeying_the_coach_dodges_skillshots(DifficultyLevel level)
    {
        const double reactionTime = 0.4;
        var (state, session) = DodgeTrainer.NewGame(level, seed: 11);
        state.Hero.MoveTo(new Position(2, 2));
        var coach = new CoachingAgent(QLearningDodgePolicy.LoadEmbedded()!);
        var learner = await Learner("x", 0, 0);
        var analysis = new AnalysisAgent();
        var planned = new List<(double Time, (int, int) Step)>();

        for (var tick = 1; session.TotalSkillshotsFired < 300; tick++)
        {
            if (tick % SessionCoordinator.CoachTickInterval == 0
                && coach.ProvideAdvice(analysis.CollectMetrics(state, session), state, learner) is { } advice)
            {
                Assert.DoesNotContain("away now", advice.Advice);
                (int, int)? step = advice.Advice.ToLower() switch
                {
                    var t when t.Contains("up") => (0, -1),
                    var t when t.Contains("down") => (0, 1),
                    var t when t.Contains("left") => (-1, 0),
                    var t when t.Contains("right") => (1, 0),
                    _ => null
                };
                if (step is { } s && advice.Priority == AdvicePriority.Urgent)
                {
                    if (advice.Advice.Contains("Press E")) planned.Add((state.GameTime + reactionTime, (0, 0)));
                    planned.Add((state.GameTime + reactionTime, s));
                    if (advice.Advice.Contains("twice")) planned.Add((state.GameTime + reactionTime + 0.2, s));
                }
            }

            foreach (var p in planned.Where(p => p.Time <= state.GameTime).ToList())
            {
                planned.Remove(p);
                state.EnqueueAction(p.Step == (0, 0)
                    ? new PlayerAction { Type = PlayerActionType.Ability2 }
                    : new PlayerAction { Type = PlayerActionType.Move, Direction = p.Step });
            }

            GameEngine.Step(state, session);
            state.Hero.CurrentHealth = state.Hero.MaxHealth;
        }

        _output.WriteLine($"{level}: {session.DodgePercentage:F1}% dodged");
        Assert.True(session.DodgePercentage >= 95, $"{session.DodgePercentage:F1}%");
    }

    // ========== WHOLE AGENT, PLAYED BY BOTS ==========

    private static async Task<(TrainingSession Session, AdviceLearner Learner, List<(DrillType Drill, double Start)> Drills)> Play(
        double skill, int seed, double minutes)
    {
        var session = new TrainingSession { CurrentDrill = DrillType.Combined };
        var state = GameState.CreateNew(session.Id, random: new Random(seed));
        state.CurrentDrill = DrillType.Combined;
        session.Start();

        var policy = QLearningDodgePolicy.LoadEmbedded()!;
        var learner = new AdviceLearner("bot", new MemoryAdviceStore());
        var game = new GameTickRunner(session, state, new SimulatedPlayer(policy, skill, new Random(seed)));
        var coach = new CoachAgentRunner(session, state, new AnalysisAgent(), new RecommendationAgent(),
            new DifficultyAgent(), new CoachingAgent(policy), learner);

        var drills = new List<(DrillType Drill, double Start)>();
        for (var tick = 1; tick <= minutes * 600; tick++)
        {
            await game.StepAsync(default);
            if (tick % SessionCoordinator.CoachTickInterval == 0) await coach.StepAsync(default);
            if (drills.LastOrDefault().Drill != session.CurrentDrill) drills.Add((session.CurrentDrill, state.GameTime));
        }
        return (session, learner, drills);
    }

    [Fact]
    public async Task Strong_player_climbs_and_weak_player_stays_low()
    {
        foreach (var skill in new[] { 1.0, 0.3, 0.1, 0.02 })
        {
            var (s, learner, drills) = await Play(skill, seed: 5, minutes: 10);
            _output.WriteLine($"skill {skill}: {s.DifficultyLevel}, LH {s.LastHitPercentage:F0}%, dodge {s.DodgePercentage:F0}%, " +
                              $"deaths {s.Deaths}, kills {s.EnemiesKilled}, advice {s.AdviceGiven}, " +
                              $"level changes {s.DifficultyAdjustments}, drills {string.Join(">", drills.Select(d => $"{d.Drill}@{d.Start:F0}"))}");
            foreach (var a in learner.Stats) _output.WriteLine($"    {a.AdviceKey} {a.TimesEffective}/{a.TimesGiven}");

            Assert.True(learner.ExperienceCount > 0);
            Assert.Contains(s.AdviceHistory, a => a.WasEffective != null);
            if (skill >= 1) Assert.True(s.DifficultyLevel >= DifficultyLevel.Expert);
            if (skill <= 0.02) Assert.Equal(DifficultyLevel.Beginner, s.DifficultyLevel);
        }
    }

    [Theory]
    [InlineData(0.3)]
    [InlineData(0.1)]
    [InlineData(0.02)]
    public async Task Player_gets_a_minute_for_every_drill(double skill)
    {
        for (var seed = 1; seed <= 5; seed++)
        {
            var (_, _, drills) = await Play(skill, seed, minutes: 10);

            // The opening drill is a diagnosis and does not have to last
            Assert.True(drills.Count > 2, "The coach must still change drills");
            Assert.True(drills[1].Start < 60, "The first real drill must not be delayed");
            for (var i = 2; i < drills.Count; i++)
                Assert.True(drills[i].Start - drills[i - 1].Start >= 59.9, $"{drills[i - 1]} -> {drills[i]}");
        }
    }

    [Fact]
    public async Task Level_does_not_bounce_up_and_down()
    {
        // Before easing off needed two bad evaluations and returning more proof: 15.9, 9.2 and 4.0
        foreach (var (skill, limit) in new[] { (0.3, 11.0), (0.5, 7.0), (1.0, 4.0) })
        {
            var sessions = new List<TrainingSession>();
            for (var seed = 1; seed <= 10; seed++) sessions.Add((await Play(skill, seed, minutes: 10)).Session);

            var changes = sessions.Average(s => s.DifficultyAdjustments);
            _output.WriteLine($"bounce {skill}: {changes:F1} level changes on average, max {sessions.Max(s => s.DifficultyAdjustments)}, " +
                              $"final {string.Join(" ", sessions.Select(s => (int)s.DifficultyLevel))}, " +
                              $"dodge {sessions.Average(s => s.DodgePercentage):F0}%");
            Assert.True(changes <= limit, $"skill {skill}: {changes} level changes");
            if (skill >= 1) Assert.All(sessions, s => Assert.Equal(DifficultyLevel.Master, s.DifficultyLevel));
        }
    }

    // ========== TRAINED MODEL ==========

    [Theory]
    [InlineData(DifficultyLevel.Beginner)]
    [InlineData(DifficultyLevel.Master)]
    public void Shipped_dodge_policy_dodges_almost_everything(DifficultyLevel level) =>
        Assert.True(Evaluation.DodgeRate(QLearningDodgePolicy.LoadEmbedded()!, level) > 98);

    [Fact]
    public void Training_from_scratch_produces_a_working_policy() =>
        Assert.True(Evaluation.DodgeRate(
            new QLearningDodgePolicy(new DodgeTrainer(123).Train(300_000)), DifficultyLevel.Advanced) > 95);
}
