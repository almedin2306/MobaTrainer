using AiAgents.MobaCoach.Application.Agents;
using AiAgents.MobaCoach.Application.DTOs;
using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Application.Learning;
using AiAgents.MobaCoach.Application.Runners;
using AiAgents.MobaCoach.Application.Simulation;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Enums;

namespace AiAgents.MobaCoach.Application.Sessions;

/// <summary>
/// What happened in one step of a live session
/// </summary>
public record SessionTick(GameTickResult Game, CoachTickResult? Coach);

/// <summary>
/// The use cases of a training session: create, start, pause, resume, stop and tick.
/// </summary>
public class SessionCoordinator
{
    /// <summary>
    /// Player name used for "Watch AI" sessions, so the bot never affects what is learned about a person
    /// </summary>
    public const string BotPlayerId = "ai-bot";

    /// <summary>
    /// The coach thinks on every 5th game tick (500 ms)
    /// </summary>
    public const int CoachTickInterval = 5;

    private static readonly TimeSpan AbandonedAfter = TimeSpan.FromMinutes(30);

    private readonly LiveSessionRegistry _registry;
    private readonly ISessionStore _store;
    private readonly IAdviceStatsStore _adviceStats;
    private readonly IDodgePolicy _dodgePolicy;
    private readonly IAnalysisAgent _analysis;
    private readonly IRecommendationAgent _recommendation;
    private readonly IDifficultyAgent _difficulty;

    public SessionCoordinator(
        LiveSessionRegistry registry,
        ISessionStore store,
        IAdviceStatsStore adviceStats,
        IDodgePolicy dodgePolicy,
        IAnalysisAgent analysis,
        IRecommendationAgent recommendation,
        IDifficultyAgent difficulty)
    {
        _registry = registry;
        _store = store;
        _adviceStats = adviceStats;
        _dodgePolicy = dodgePolicy;
        _analysis = analysis;
        _recommendation = recommendation;
        _difficulty = difficulty;
    }

    public async Task<LiveSession> CreateAsync(string playerId, bool playedByBot, CancellationToken ct, Random? random = null)
    {
        // Go on where the player stopped. If that is too hard today, the coach soon lowers it.
        // The bot always starts at the bottom, so that watching it shows the coach raising the level
        var previous = playedByBot ? null : (await _store.GetRecentAsync(playerId, 1, ct)).FirstOrDefault();

        var session = new TrainingSession
        {
            DifficultyLevel = previous?.DifficultyLevel ?? DifficultyLevel.Beginner,
            PlayerId = playedByBot ? BotPlayerId : playerId,
            CurrentDrill = DrillType.Combined // Shows every skill at once, so the coach learns what is weak
        };

        var state = GameState.CreateNew(session.Id, session.DifficultyLevel, random);
        state.CurrentDrill = session.CurrentDrill;

        var learner = new AdviceLearner(session.PlayerId, _adviceStats);
        await learner.LoadStateAsync(ct);

        var live = new LiveSession
        {
            Session = session,
            State = state,
            Game = new GameTickRunner(session, state,
                playedByBot ? new SimulatedPlayer(_dodgePolicy, random: random) : null),
            Coach = new CoachAgentRunner(session, state, _analysis, _recommendation, _difficulty,
                new CoachingAgent(_dodgePolicy), learner)
        };

        await _store.AddAsync(session, ct);
        _registry.Add(live);
        return live;
    }

    public Task<bool> StartAsync(LiveSession live, CancellationToken ct) =>
        TransitionAsync(live, SessionStatus.Initializing, s => s.Start(), ct);

    public Task<bool> PauseAsync(LiveSession live, CancellationToken ct) =>
        TransitionAsync(live, SessionStatus.Active, s => s.Pause(), ct);

    public Task<bool> ResumeAsync(LiveSession live, CancellationToken ct) =>
        TransitionAsync(live, SessionStatus.Paused, s => s.Resume(), ct);

    /// <summary>
    /// Finish a session and store everything that was learned
    /// </summary>
    public async Task StopAsync(LiveSession live, CancellationToken ct)
    {
        await live.Gate.WaitAsync(ct);
        try
        {
            if (_registry.Find(live.Session.Id) == null) return;

            // When an earlier attempt could not save, the session has ended but is still registered
            if (live.Session.EndedAt == null) live.Session.End(cancelled: live.Session.StartedAt == null);

            // Not cancellable: a browser closing the request must not lose the session
            await SaveAsync(live, CancellationToken.None);
            _registry.Remove(live.Session.Id);
        }
        finally
        {
            live.Gate.Release();
        }
    }

    /// <summary>
    /// Advance a running session by one tick (null = it is not running)
    /// </summary>
    public async Task<SessionTick?> TickAsync(LiveSession live, CancellationToken ct)
    {
        await live.Gate.WaitAsync(ct);
        try
        {
            var game = await live.Game.StepAsync(ct);
            if (game == null) return null;

            live.LastActivity = DateTime.UtcNow;
            live.TickCounter++;

            var coach = live.TickCounter % CoachTickInterval == 0 ? await live.Coach.StepAsync(ct) : null;

            // Writing at every evaluation (15 s) is enough; writing every tick made the game slow down over time
            if (coach is { WasEvaluation: true }) await SaveAsync(live, ct);

            return new SessionTick(game, coach);
        }
        finally
        {
            live.Gate.Release();
        }
    }

    /// <summary>
    /// Finish sessions that nobody has played for a while
    /// </summary>
    public async Task StopAbandonedAsync(CancellationToken ct)
    {
        var limit = DateTime.UtcNow - AbandonedAfter;
        foreach (var live in _registry.All.Where(l => !l.IsRunning && l.LastActivity < limit).ToList())
        {
            await StopAsync(live, ct);
        }
    }

    /// <summary>
    /// Forget what was learned about a player, also in sessions that are open right now
    /// </summary>
    public async Task ForgetPlayerAsync(string playerId, CancellationToken ct)
    {
        await _adviceStats.ClearAsync(playerId, ct);

        foreach (var live in _registry.All.Where(l => l.Session.PlayerId == playerId).ToList())
        {
            await live.Gate.WaitAsync(ct);
            try
            {
                await live.Coach.Learner.ResetAsync(ct);
            }
            finally
            {
                live.Gate.Release();
            }
        }
    }

    private async Task<bool> TransitionAsync(
        LiveSession live, SessionStatus expected, Action<TrainingSession> change, CancellationToken ct)
    {
        await live.Gate.WaitAsync(ct);
        try
        {
            if (live.Session.Status != expected) return false;

            change(live.Session);
            live.LastActivity = DateTime.UtcNow;
            await SaveAsync(live, CancellationToken.None);
            return true;
        }
        finally
        {
            live.Gate.Release();
        }
    }

    private async Task SaveAsync(LiveSession live, CancellationToken ct)
    {
        await _store.SaveAsync(live.Session, ct);
        await live.Coach.Learner.SaveStateAsync(ct);
    }
}
