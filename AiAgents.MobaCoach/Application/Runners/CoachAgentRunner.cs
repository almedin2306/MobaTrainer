using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using AiAgents.Core.Abstractions;
using AiAgents.MobaCoach.Application.DTOs;
using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Enums;
using AiAgents.MobaCoach.Domain.Rules;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Application.Runners;

/// <summary>
/// Main Coach Agent Runner - orchestrates the Sense → Think → Act → Learn cycle.
/// This runner coordinates all sub-agents and produces CoachTickResult for each tick.
/// 
/// IMPORTANT: This is where the agent logic lives, NOT in the Web layer.
/// All thresholds, decisions, and state updates happen here.
/// </summary>
public class CoachAgentRunner : IAgentRunner<CoachTickResult>
{
    private readonly IAnalysisAgent _analysisAgent;
    private readonly IRecommendationAgent _recommendationAgent;
    private readonly IDifficultyAgent _difficultyAgent;
    private readonly ICoachingAgent _coachingAgent;
    private readonly IGameStateService _gameStateService;
    private readonly IServiceProvider _serviceProvider;

    private Guid _activeSessionId;
    private double _lastEvaluationTime = 0;

    public bool IsActive { get; private set; } = true;

    public CoachAgentRunner(
        IAnalysisAgent analysisAgent,
        IRecommendationAgent recommendationAgent,
        IDifficultyAgent difficultyAgent,
        ICoachingAgent coachingAgent,
        IGameStateService gameStateService,
        IServiceProvider serviceProvider)
    {
        _analysisAgent = analysisAgent;
        _recommendationAgent = recommendationAgent;
        _difficultyAgent = difficultyAgent;
        _coachingAgent = coachingAgent;
        _gameStateService = gameStateService;
        _serviceProvider = serviceProvider;
    }

    /// <summary>
    /// Set the active session for this runner.
    /// </summary>
    public void SetActiveSession(Guid sessionId)
    {
        _activeSessionId = sessionId;
        _lastEvaluationTime = 0;
    }

    /// <summary>
    /// Check if there is work to do.
    /// </summary>
    public Task<bool> HasWorkAsync(CancellationToken ct)
    {
        if (_activeSessionId == Guid.Empty) return Task.FromResult(false);

        var state = _gameStateService.GetState(_activeSessionId);
        return Task.FromResult(state != null && !state.IsPaused);
    }

    /// <summary>
    /// Execute one tick of the coach agent cycle: Sense → Think → Act → Learn.
    /// 
    /// This method is:
    /// - SHORT: Does minimal work per tick
    /// - NON-BLOCKING: No long-running operations
    /// - IDEMPOTENT: Returns null when no work to do
    /// </summary>
    public async Task<CoachTickResult?> StepAsync(CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();

        // ============================================================
        // VALIDATION: Check if we have work to do
        // ============================================================
        if (!IsActive || _activeSessionId == Guid.Empty)
        {
            return null;
        }

        var state = _gameStateService.GetState(_activeSessionId);
        if (state == null || state.IsPaused)
        {
            return null; // No work - idempotent behavior
        }

        // Create a scope to access scoped services (ISessionService)
        using var scope = _serviceProvider.CreateScope();
        var sessionService = scope.ServiceProvider.GetRequiredService<ISessionService>();

        var session = await sessionService.GetSessionAsync(_activeSessionId, ct);
        if (session == null || session.Status != SessionStatus.Active)
        {
            return null; // No active session
        }

        // ============================================================
        // SENSE PHASE: Collect current metrics
        // ============================================================
        var metrics = await _analysisAgent.CollectMetricsAsync(state, session, ct);

        // ============================================================
        // THINK PHASE: Make decisions based on metrics
        // ============================================================
        DrillRecommendation? drillRecommendation = null;
        DifficultyAdjustment? difficultyAdjustment = null;
        var drillChanged = false;
        var difficultyChanged = false;

        // Only evaluate drill/difficulty periodically (not every tick)
        var shouldEvaluate = CoachingRules.ShouldEvaluateMetrics(
            session.GameTimeSeconds,
            _lastEvaluationTime);

        if (shouldEvaluate)
        {
            // Recommend drill
            drillRecommendation = _recommendationAgent.RecommendDrill(
                metrics,
                session.CurrentDrill,
                session.IterationsWithoutImprovement);

            if (drillRecommendation.IsChange)
            {
                drillChanged = true;
            }

            // Evaluate difficulty with consecutive good evaluations tracking
            difficultyAdjustment = _difficultyAgent.EvaluateDifficulty(
                metrics,
                session.DifficultyLevel,
                state.DifficultySettings,
                session.ConsecutiveGoodEvaluations,
                session.GameTimeSeconds);

            // Track consecutive good evaluations for gradual difficulty increase
            if (difficultyAdjustment.IsGoodPerformance)
            {
                session.ConsecutiveGoodEvaluations++;
            }
            else
            {
                session.ConsecutiveGoodEvaluations = 0;
            }

            if (difficultyAdjustment.WasAdjusted)
            {
                difficultyChanged = true;
                session.ConsecutiveGoodEvaluations = 0; // Reset after adjustment
            }

            _lastEvaluationTime = session.GameTimeSeconds;
        }

        // ============================================================
        // ACT PHASE: Apply decisions and provide advice
        // ============================================================

        // Apply drill change
        if (drillChanged && drillRecommendation != null)
        {
            session.CurrentDrill = drillRecommendation.RecommendedDrill;
            state.CurrentDrill = drillRecommendation.RecommendedDrill;
            session.DrillChanges++;
            session.IterationsWithoutImprovement = 0; // Reset counter on drill change
        }

        // Apply difficulty change
        if (difficultyChanged && difficultyAdjustment != null)
        {
            session.DifficultyLevel = difficultyAdjustment.NewLevel;
            state.DifficultySettings = DifficultySettings.ForLevel(difficultyAdjustment.NewLevel);
            session.DifficultyAdjustments++;
        }

        // Track effectiveness of previous advice before getting new advice
        TrackAdviceEffectiveness(session, metrics);

        // Get real-time advice (with learning from effectiveness)
        var advice = _coachingAgent.ProvideAdvice(metrics, state, session);
        var adviceGiven = advice != null;

        if (adviceGiven && advice != null)
        {
            session.RecordAdvice(advice.Advice, advice.Reason);

            // Store for effectiveness tracking
            session.LastAdviceGiven = advice.AdviceKey;
            session.LastAdviceTargetMetric = advice.TargetMetric;
            session.LastAdviceMetricValue = GetMetricValue(metrics, advice.TargetMetric);
        }

        // ============================================================
        // LEARN PHASE: Track improvement and update learning state
        // ============================================================
        var currentScore = metrics.OverallScore;
        var previousScore = session.LastRecordedScore;
        var detectedImprovement = false;

        if (shouldEvaluate)
        {
            detectedImprovement = CoachingRules.HasSignificantImprovement(currentScore, previousScore);

            if (detectedImprovement)
            {
                // Reset no-improvement counter when we see improvement
                session.IterationsWithoutImprovement = 0;
            }
            else if (!drillChanged)
            {
                // Increment counter only if drill wasn't just changed
                session.IterationsWithoutImprovement++;
            }

            // Update tracked score
            session.LastRecordedScore = currentScore;

            // Record metrics snapshot
            session.RecordMetrics(metrics);
        }

        // Update session tick count
        session.TickCount++;

        // Persist session changes
        await sessionService.UpdateSessionAsync(session, ct);

        stopwatch.Stop();

        // ============================================================
        // BUILD RESULT: Package everything for logging/UI
        // ============================================================
        return new CoachTickResult
        {
            TickId = Guid.NewGuid(),
            Timestamp = DateTime.UtcNow,
            Duration = stopwatch.Elapsed,
            HadWork = true,
            SessionId = _activeSessionId,
            GameTime = session.GameTimeSeconds,
            TickNumber = session.TickCount,

            // SENSE
            Metrics = metrics,

            // THINK
            DrillRecommendation = drillRecommendation,
            DifficultyAdjustment = difficultyAdjustment,

            // ACT
            CurrentDrill = session.CurrentDrill,
            CurrentDifficulty = session.DifficultyLevel,
            Advice = advice,

            // LEARN
            DetectedImprovement = detectedImprovement,
            IterationsWithoutImprovement = session.IterationsWithoutImprovement,
            ConsecutiveGoodEvaluations = session.ConsecutiveGoodEvaluations,
            CurrentScore = currentScore,
            PreviousScore = previousScore,

            // Game state summary
            HeroPosition = state.Hero.Position,
            HeroHealthPercentage = state.Hero.HealthPercentage,
            ActiveMinions = state.Minions.Count(m => m.IsAlive),
            ActiveProjectiles = state.Projectiles.Count(p => p.IsActive),

            // Event flags
            DrillChanged = drillChanged,
            DifficultyChanged = difficultyChanged,
            AdviceGiven = adviceGiven,

            Message = $"Tick #{session.TickCount}: " +
                     (drillChanged ? $"Drill→{session.CurrentDrill} " : "") +
                     (difficultyChanged ? $"Difficulty→{session.DifficultyLevel} " : "") +
                     (adviceGiven ? $"Advice: {advice?.Advice}" : "")
        };
    }

    public void Stop()
    {
        IsActive = false;
    }

    public void Resume()
    {
        IsActive = true;
    }

    /// <summary>
    /// Track if previous advice was effective by checking if the target metric improved
    /// </summary>
    private void TrackAdviceEffectiveness(TrainingSession session, GameMetrics currentMetrics)
    {
        if (string.IsNullOrEmpty(session.LastAdviceGiven) || string.IsNullOrEmpty(session.LastAdviceTargetMetric))
            return;

        var currentValue = GetMetricValue(currentMetrics, session.LastAdviceTargetMetric);
        var previousValue = session.LastAdviceMetricValue;

        // Consider it effective if the metric improved by at least 5%
        var improved = currentValue > previousValue + 5;

        // Update effectiveness tracker
        if (!session.AdviceEffectivenessTracker.ContainsKey(session.LastAdviceGiven))
        {
            session.AdviceEffectivenessTracker[session.LastAdviceGiven] = new AdviceEffectiveness
            {
                AdviceKey = session.LastAdviceGiven
            };
        }

        var tracker = session.AdviceEffectivenessTracker[session.LastAdviceGiven];
        tracker.TimesGiven++;
        if (improved)
        {
            tracker.TimesEffective++;
        }

        // Clear last advice
        session.LastAdviceGiven = null;
        session.LastAdviceTargetMetric = null;
    }

    /// <summary>
    /// Get the value of a specific metric by name
    /// </summary>
    private double GetMetricValue(GameMetrics metrics, string metricName)
    {
        return metricName switch
        {
            "LastHit" => metrics.LastHitPercentage,
            "Dodge" => metrics.DodgePercentage,
            "Positioning" => metrics.PositioningScore,
            "Health" => metrics.CurrentHealthPercentage,
            _ => 0
        };
    }
}