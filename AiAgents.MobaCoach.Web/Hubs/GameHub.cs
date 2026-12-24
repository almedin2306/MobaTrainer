using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using AiAgents.MobaCoach.Application.DTOs;
using AiAgents.MobaCoach.Application.Sessions;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Enums;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Web.Hubs;

/// <summary>
/// Real-time channel: receives player input and sends out game state and coach decisions.
/// Contains no game rules.
/// </summary>
public class GameHub : Hub
{
    private static readonly ConcurrentDictionary<string, Guid> ConnectionSessions = new();

    private readonly LiveSessionRegistry _registry;
    private readonly SessionCoordinator _coordinator;

    public GameHub(LiveSessionRegistry registry, SessionCoordinator coordinator)
    {
        _registry = registry;
        _coordinator = coordinator;
    }

    // ========== SESSION ==========

    public async Task JoinSession(Guid sessionId)
    {
        var live = _registry.Find(sessionId);
        if (live == null)
        {
            await Clients.Caller.SendAsync("Error", "Session not found");
            return;
        }

        await LeaveSession();
        await Groups.AddToGroupAsync(Context.ConnectionId, sessionId.ToString());
        ConnectionSessions[Context.ConnectionId] = sessionId;

        await Clients.Caller.SendAsync("JoinedSession", new
        {
            SessionId = sessionId,
            Status = live.Session.Status.ToString(),
            CurrentDrill = live.Session.CurrentDrill.ToString(),
            DifficultyLevel = live.Session.DifficultyLevel.ToString()
        });
    }

    public async Task LeaveSession()
    {
        if (ConnectionSessions.TryRemove(Context.ConnectionId, out var sessionId))
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, sessionId.ToString());
        }
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (ConnectionSessions.TryRemove(Context.ConnectionId, out var sessionId)
            && !ConnectionSessions.Values.Contains(sessionId)
            && _registry.Find(sessionId) is { } live)
        {
            // Nobody is watching any more. Pause, so the hero does not die while the player is gone
            await _coordinator.PauseAsync(live, CancellationToken.None);
        }

        await base.OnDisconnectedAsync(exception);
    }

    // ========== PLAYER INPUT ==========

    public void Move(int x, int y) =>
        Enqueue(new PlayerAction { Type = PlayerActionType.Move, TargetPosition = new Position(x, y) });

    public void KeyboardMove(string direction)
    {
        (int, int)? step = direction switch
        {
            "up" => (0, -1),
            "down" => (0, 1),
            "left" => (-1, 0),
            "right" => (1, 0),
            _ => null
        };

        if (step != null) Enqueue(new PlayerAction { Type = PlayerActionType.Move, Direction = step });
    }

    public void AttackNearest() => Enqueue(new PlayerAction { Type = PlayerActionType.Attack });

    public void UseAbility1() => Enqueue(new PlayerAction { Type = PlayerActionType.Ability1 });

    public void UseAbility2() => Enqueue(new PlayerAction { Type = PlayerActionType.Ability2 });

    private void Enqueue(PlayerAction action)
    {
        if (ConnectionSessions.TryGetValue(Context.ConnectionId, out var sessionId)
            && _registry.Find(sessionId) is { IsRunning: true } live
            && live.Session.PlayerId != SessionCoordinator.BotPlayerId)
        {
            live.State.EnqueueAction(action);
        }
    }

    // ========== BROADCASTS (called by GameLoopWorker) ==========

    public static async Task BroadcastAsync(IHubContext<GameHub> hub, SessionTick tick, CancellationToken ct)
    {
        var clients = hub.Clients.Group(tick.Game.SessionId.ToString());

        await clients.SendAsync("GameState", tick.Game, ct);
        if (tick.Coach is { } coach) await clients.SendAsync("CoachUpdate", MapCoach(coach), ct);
    }

    private static object MapCoach(CoachTickResult c) => new
    {
        c.GameTime,
        CurrentDrill = c.CurrentDrill.ToString(),
        CurrentDifficulty = c.CurrentDifficulty.ToString(),
        c.DrillChanged,
        c.DifficultyChanged,
        c.WasEvaluation,

        Sense = new
        {
            // null = no data yet
            LastHitPct = c.Metrics!.RecentMinions > 0 ? c.Metrics.RecentLastHitPercentage : (double?)null,
            DodgePct = c.Metrics.RecentSkillshots > 0 ? c.Metrics.RecentDodgePercentage : (double?)null,
            c.Metrics.PositioningScore,
            c.Metrics.OverallScore,
            HealthPct = c.HeroHealthPercentage
        },

        Think = new
        {
            Drill = c.DrillRecommendation?.Reason,
            Difficulty = c.DifficultyAdjustment?.Reason,
            GoodStreak = c.ConsecutiveGoodEvaluations
        },

        Act = c.Advice == null ? null : new
        {
            c.Advice.Advice,
            c.Advice.Reason,
            Priority = c.Advice.Priority.ToString(),
            c.Advice.AdviceKey,
            c.Advice.LearnedEffectiveness
        },

        Learn = new
        {
            Outcomes = c.LearnedOutcomes,
            c.CurrentScore,
            ScoreChange = c.CurrentScore - c.PreviousScore,
            c.DetectedImprovement
        }
    };
}
