using System.Diagnostics;
using AiAgents.Core.Abstractions;
using AiAgents.MobaCoach.Application.DTOs;
using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Application.Learning;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Enums;
using AiAgents.MobaCoach.Domain.Rules;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Application.Runners;

/// <summary>
/// What the coach perceives in one tick
/// </summary>
/// <param name="Outcomes">Results of earlier advice that can now be judged</param>
/// <param name="IsEvaluation">Whether it is time to reconsider drill and difficulty</param>
public record CoachPercept(GameMetrics Metrics, List<AdviceOutcome> Outcomes, bool IsEvaluation);

/// <summary>
/// What the coach decided to do in one tick (null = leave as is)
/// </summary>
public record CoachDecision(DrillRecommendation? Drill, DifficultyAdjustment? Difficulty, CoachAdviceResult? Advice);

/// <summary>
/// What the coach can learn from one tick
/// </summary>
public record CoachExperience(CoachPercept Percept, CoachTickResult Result);

/// <summary>
/// The Coach Agent of one training session. The base class runs the
/// Sense → Think → Act → Learn cycle; each phase is one method below.
/// </summary>
public class CoachAgentRunner : SoftwareAgent<CoachPercept, CoachDecision, CoachTickResult, CoachExperience>,
    IAgentRunner<CoachTickResult>
{
    private readonly TrainingSession _session;
    private readonly GameState _state;
    private readonly IAnalysisAgent _analysis;
    private readonly IRecommendationAgent _recommendation;
    private readonly IDifficultyAgent _difficulty;
    private readonly ICoachingAgent _coaching;
    private readonly AdviceLearner _learner;
    private readonly AdviceOutcomeTracker _outcomes = new();
    private readonly Stopwatch _stopwatch = new();

    // How often each level turned out to be too hard in this session
    private readonly Dictionary<DifficultyLevel, int> _timesTooHard = new();

    private int _badStreak;
    private double _lastEvaluationTime;

    // The opening drill only shows what the player needs, so it may end as soon as that is known
    private double _drillStartedAt = double.NegativeInfinity;

    public CoachAgentRunner(
        TrainingSession session,
        GameState state,
        IAnalysisAgent analysis,
        IRecommendationAgent recommendation,
        IDifficultyAgent difficulty,
        ICoachingAgent coaching,
        AdviceLearner learner)
    {
        _session = session;
        _state = state;
        _analysis = analysis;
        _recommendation = recommendation;
        _difficulty = difficulty;
        _coaching = coaching;
        _learner = learner;
    }

    public override string AgentName => "Coach";

    public AdviceLearner Learner => _learner;

    private bool HasWork => IsActive && _session.Status == SessionStatus.Active && !_state.IsPaused;

    public Task<bool> HasWorkAsync(CancellationToken ct) => Task.FromResult(HasWork);

    // ========== SENSE ==========

    protected override Task<CoachPercept?> SenseAsync(CancellationToken ct)
    {
        if (!HasWork) return Task.FromResult<CoachPercept?>(null);

        _stopwatch.Restart();

        return Task.FromResult<CoachPercept?>(new CoachPercept(
            _analysis.CollectMetrics(_state, _session),
            _outcomes.CollectOutcomes(_state, _session),
            CoachingRules.ShouldEvaluateMetrics(_state.GameTime, _lastEvaluationTime)));
    }

    // ========== THINK ==========

    protected override Task<CoachDecision> ThinkAsync(CoachPercept percept, CancellationToken ct)
    {
        DrillRecommendation? drill = null;
        DifficultyAdjustment? difficulty = null;

        if (percept.IsEvaluation)
        {
            drill = _recommendation.RecommendDrill(
                percept.Metrics, _session.CurrentDrill, _session.IterationsWithoutImprovement,
                _state.GameTime - _drillStartedAt);

            var nextLevel = CoachingRules.AdjustDifficulty(_session.DifficultyLevel, +1);

            difficulty = _difficulty.EvaluateDifficulty(
                percept.Metrics, _session.DifficultyLevel, _state.DifficultySettings.TargetSuccessRate,
                new DifficultyHistory(_session.ConsecutiveGoodEvaluations, _badStreak,
                    CoachingRules.RequiredStreak(_timesTooHard.GetValueOrDefault(nextLevel))),
                _state.GameTime);
        }

        var advice = _coaching.ProvideAdvice(percept.Metrics, _state, _learner);

        return Task.FromResult(new CoachDecision(drill, difficulty, advice));
    }

    // ========== ACT ==========

    protected override Task<CoachTickResult> ActAsync(CoachPercept percept, CoachDecision decision, CancellationToken ct)
    {
        if (decision.Drill is { IsChange: true } drill)
        {
            _session.CurrentDrill = _state.CurrentDrill = drill.RecommendedDrill;
            _session.DrillChanges++;
            _drillStartedAt = _state.GameTime;
            _session.IterationsWithoutImprovement = 0;
        }

        if (decision.Difficulty is { } difficulty)
        {
            _session.ConsecutiveGoodEvaluations = difficulty.GoodStreak;
            _badStreak = difficulty.BadStreak;

            if (difficulty.WasAdjusted)
            {
                if (difficulty.Direction < 0)
                {
                    var tooHard = _session.DifficultyLevel;
                    _timesTooHard[tooHard] = _timesTooHard.GetValueOrDefault(tooHard) + 1;
                }

                _session.DifficultyLevel = difficulty.NewLevel;
                _state.ApplyDifficulty(difficulty.NewLevel);
                _session.DifficultyAdjustments++;
            }
        }

        if (decision.Advice is { } advice)
        {
            var record = _session.RecordAdvice(advice.Advice, advice.Reason, advice.AdviceKey);

            // Urgent advice may repeat every second; judge one instance at a time
            if (!_outcomes.IsPending(advice.AdviceKey))
            {
                _outcomes.Watch(record, advice.Target, _state, _session);
            }
        }

        _session.TickCount++;

        return Task.FromResult(new CoachTickResult
        {
            Duration = _stopwatch.Elapsed,
            SessionId = _session.Id,
            GameTime = _state.GameTime,
            TickNumber = _session.TickCount,
            WasEvaluation = percept.IsEvaluation,

            Metrics = percept.Metrics,
            DrillRecommendation = decision.Drill,
            DifficultyAdjustment = decision.Difficulty,
            CurrentDrill = _session.CurrentDrill,
            CurrentDifficulty = _session.DifficultyLevel,
            Advice = decision.Advice,
            ConsecutiveGoodEvaluations = _session.ConsecutiveGoodEvaluations,

            HeroPosition = _state.Hero.Position,
            HeroHealthPercentage = _state.Hero.HealthPercentage,
            ActiveMinions = _state.Minions.Count,
            ActiveProjectiles = _state.Projectiles.Count,

            DrillChanged = decision.Drill?.IsChange ?? false,
            DifficultyChanged = decision.Difficulty?.WasAdjusted ?? false,
            AdviceGiven = decision.Advice != null
        });
    }

    protected override CoachExperience CreateExperience(CoachPercept percept, CoachDecision decision, CoachTickResult result) =>
        new(percept, result);

    // ========== LEARN ==========

    protected override async Task LearnAsync(CoachExperience experience, CancellationToken ct)
    {
        var (percept, result) = experience;

        // Which advice works for this player?
        foreach (var outcome in percept.Outcomes)
        {
            await _learner.LearnFromExperienceAsync(outcome, ct);
        }

        result.LearnedOutcomes = percept.Outcomes;

        // Is the player getting better?
        var isFirst = _session.MetricsHistory.Count == 0;
        result.CurrentScore = percept.Metrics.OverallScore;
        result.PreviousScore = isFirst ? result.CurrentScore : _session.LastRecordedScore;

        if (percept.IsEvaluation)
        {
            result.DetectedImprovement =
                CoachingRules.HasSignificantImprovement(result.CurrentScore, result.PreviousScore);

            // Staying at a good level is not stagnation, and too little data is not evidence of it
            var isStagnating = !result.DetectedImprovement
                               && CoachingRules.HasEnoughData(percept.Metrics)
                               && result.DifficultyAdjustment is { IsGoodPerformance: false };

            _session.IterationsWithoutImprovement = isStagnating && !result.DrillChanged
                ? _session.IterationsWithoutImprovement + 1
                : 0;

            _session.LastRecordedScore = result.CurrentScore;
            _session.RecordMetrics(percept.Metrics);
            _lastEvaluationTime = _state.GameTime;
        }

        result.IterationsWithoutImprovement = _session.IterationsWithoutImprovement;
    }
}
