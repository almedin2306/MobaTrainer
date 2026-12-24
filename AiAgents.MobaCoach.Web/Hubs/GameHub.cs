using Microsoft.AspNetCore.SignalR;
using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Application.Runners;
using AiAgents.MobaCoach.Application.DTOs;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Enums;
using AiAgents.MobaCoach.Domain.ValueObjects;

namespace AiAgents.MobaCoach.Web.Hubs;

/// <summary>
/// SignalR hub for real-time game communication.
/// Handles player input and broadcasts game state updates.
/// 
/// This is a THIN hub - no game logic here, only transport.
/// All game logic is in the Application layer runners.
/// </summary>
public class GameHub : Hub
{
    private readonly IGameStateService _gameStateService;
    private readonly ISessionService _sessionService;
    private readonly CoachAgentRunner _coachRunner;
    private readonly GameTickRunner _gameRunner;
    private readonly ILogger<GameHub> _logger;

    // Track which session each connection is in
    private static readonly Dictionary<string, Guid> ConnectionSessions = new();

    public GameHub(
        IGameStateService gameStateService,
        ISessionService sessionService,
        CoachAgentRunner coachRunner,
        GameTickRunner gameRunner,
        ILogger<GameHub> logger)
    {
        _gameStateService = gameStateService;
        _sessionService = sessionService;
        _coachRunner = coachRunner;
        _gameRunner = gameRunner;
        _logger = logger;
    }

    /// <summary>
    /// Client joins a game session.
    /// </summary>
    public async Task JoinSession(Guid sessionId)
    {
        var session = await _sessionService.GetSessionAsync(sessionId, CancellationToken.None);

        if (session == null)
        {
            await Clients.Caller.SendAsync("Error", "Session not found");
            return;
        }

        // Add connection to session group
        await Groups.AddToGroupAsync(Context.ConnectionId, sessionId.ToString());
        ConnectionSessions[Context.ConnectionId] = sessionId;

        _logger.LogInformation("Client {ConnectionId} joined session {SessionId}",
            Context.ConnectionId, sessionId);

        // Send current state to the joining client
        var state = _gameStateService.GetState(sessionId);
        if (state != null)
        {
            await Clients.Caller.SendAsync("GameState", MapGameState(state, session));
        }

        await Clients.Caller.SendAsync("JoinedSession", new
        {
            SessionId = sessionId,
            Status = session.Status.ToString(),
            CurrentDrill = session.CurrentDrill.ToString(),
            DifficultyLevel = session.DifficultyLevel.ToString()
        });
    }

    /// <summary>
    /// Client leaves the current session.
    /// </summary>
    public async Task LeaveSession()
    {
        if (ConnectionSessions.TryGetValue(Context.ConnectionId, out var sessionId))
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, sessionId.ToString());
            ConnectionSessions.Remove(Context.ConnectionId);

            _logger.LogInformation("Client {ConnectionId} left session {SessionId}",
                Context.ConnectionId, sessionId);
        }
    }

    /// <summary>
    /// Handle player movement input (mouse click position).
    /// </summary>
    public async Task Move(int x, int y)
    {
        if (!ConnectionSessions.TryGetValue(Context.ConnectionId, out var sessionId))
        {
            await Clients.Caller.SendAsync("Error", "Not in a session");
            return;
        }

        var state = _gameStateService.GetState(sessionId);
        if (state == null || state.IsPaused)
            return;

        // Clamp to grid bounds
        x = Math.Clamp(x, 0, Position.GridWidth - 1);
        y = Math.Clamp(y, 0, Position.GridHeight - 1);

        // Queue the move action
        state.EnqueueAction(new PlayerAction
        {
            Type = PlayerActionType.Move,
            TargetPosition = new Position(x, y),
            Timestamp = DateTime.UtcNow
        });

        _logger.LogDebug("Player move to ({X}, {Y}) in session {SessionId}", x, y, sessionId);
    }

    /// <summary>
    /// Handle player attack input.
    /// </summary>
    public async Task Attack(int? targetX = null, int? targetY = null, Guid? targetId = null)
    {
        if (!ConnectionSessions.TryGetValue(Context.ConnectionId, out var sessionId))
        {
            await Clients.Caller.SendAsync("Error", "Not in a session");
            return;
        }

        var state = _gameStateService.GetState(sessionId);
        if (state == null || state.IsPaused)
            return;

        // Queue the attack action
        var action = new PlayerAction
        {
            Type = PlayerActionType.Attack,
            TargetId = targetId,
            Timestamp = DateTime.UtcNow
        };

        if (targetX.HasValue && targetY.HasValue)
        {
            action = action with { TargetPosition = new Position(targetX.Value, targetY.Value) };
        }

        state.EnqueueAction(action);

        _logger.LogDebug("Player attack in session {SessionId}", sessionId);
    }

    /// <summary>
    /// Attack the nearest target (for Space key).
    /// Prioritizes last-hittable minions, then closest enemy.
    /// </summary>
    public async Task AttackNearest()
    {
        if (!ConnectionSessions.TryGetValue(Context.ConnectionId, out var sessionId))
        {
            await Clients.Caller.SendAsync("Error", "Not in a session");
            return;
        }

        var state = _gameStateService.GetState(sessionId);
        if (state == null || state.IsPaused)
            return;

        // Queue attack action with no target - GameTickRunner will find nearest
        state.EnqueueAction(new PlayerAction
        {
            Type = PlayerActionType.Attack,
            Timestamp = DateTime.UtcNow
        });

        _logger.LogDebug("Player attack nearest in session {SessionId}", sessionId);
    }

    /// <summary>
    /// Handle ability 1 input.
    /// </summary>
    public async Task UseAbility1()
    {
        if (!ConnectionSessions.TryGetValue(Context.ConnectionId, out var sessionId))
            return;

        var state = _gameStateService.GetState(sessionId);
        if (state == null || state.IsPaused)
            return;

        state.EnqueueAction(new PlayerAction
        {
            Type = PlayerActionType.Ability1,
            Timestamp = DateTime.UtcNow
        });
    }

    /// <summary>
    /// Handle ability 2 input.
    /// </summary>
    public async Task UseAbility2()
    {
        if (!ConnectionSessions.TryGetValue(Context.ConnectionId, out var sessionId))
            return;

        var state = _gameStateService.GetState(sessionId);
        if (state == null || state.IsPaused)
            return;

        state.EnqueueAction(new PlayerAction
        {
            Type = PlayerActionType.Ability2,
            Timestamp = DateTime.UtcNow
        });
    }

    /// <summary>
    /// Handle keyboard input for movement (WASD).
    /// </summary>
    public async Task KeyboardMove(string direction)
    {
        if (!ConnectionSessions.TryGetValue(Context.ConnectionId, out var sessionId))
            return;

        var state = _gameStateService.GetState(sessionId);
        if (state == null || state.IsPaused)
            return;

        var currentPos = state.Hero.Position;
        Position newPos = direction.ToLower() switch
        {
            "w" or "up" => new Position(currentPos.X, currentPos.Y - 1),
            "s" or "down" => new Position(currentPos.X, currentPos.Y + 1),
            "a" or "left" => new Position(currentPos.X - 1, currentPos.Y),
            "d" or "right" => new Position(currentPos.X + 1, currentPos.Y),
            _ => currentPos
        };

        if (newPos != currentPos)
        {
            state.EnqueueAction(new PlayerAction
            {
                Type = PlayerActionType.Move,
                TargetPosition = newPos,
                Timestamp = DateTime.UtcNow
            });
        }
    }

    /// <summary>
    /// Called when a client disconnects.
    /// </summary>
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        await LeaveSession();
        await base.OnDisconnectedAsync(exception);
    }

    // ========== BROADCAST METHODS (called by GameLoopWorker) ==========

    /// <summary>
    /// Broadcast game state to all clients in a session.
    /// </summary>
    public static async Task BroadcastGameState(
        IHubContext<GameHub> hubContext,
        Guid sessionId,
        GameTickResult gameResult,
        TrainingSession session,
        GameState? state)
    {
        var stateDto = new
        {
            GameTime = gameResult.GameTime,
            Hero = new
            {
                X = gameResult.HeroPosition.X,
                Y = gameResult.HeroPosition.Y,
                HealthPercentage = gameResult.HeroHealth,
                CanAttack = true,
                Ability1Ready = state?.Hero.CanUseAbility1 ?? false,
                Ability1Cooldown = state?.Hero.Ability1CooldownRemaining ?? 0,
                Ability2Ready = state?.Hero.CanUseAbility2 ?? false,
                Ability2Cooldown = state?.Hero.Ability2CooldownRemaining ?? 0,
                DoubleDashActive = state?.DoubleDashActive ?? false
            },
            Minions = gameResult.Minions.Select(m => new
            {
                Id = m.Id,
                X = m.X,
                Y = m.Y,
                HealthPercentage = m.HealthPercentage,
                IsLastHittable = m.IsLastHittable
            }),
            Enemies = gameResult.Enemies.Select(e => new
            {
                Id = e.Id,
                X = e.X,
                Y = e.Y,
                HealthPercentage = e.HealthPercentage,
                Type = e.Type,
                CanAttack = e.CanAttack
            }),
            Projectiles = gameResult.Projectiles.Select(p => new
            {
                Id = p.Id,
                X = p.X,
                Y = p.Y,
                VelocityX = p.VelocityX,
                VelocityY = p.VelocityY,
                Width = p.Width
            }),
            EnemyProjectiles = gameResult.EnemyProjectiles.Select(ep => new
            {
                Id = ep.Id,
                X = ep.X,
                Y = ep.Y,
                TargetX = ep.TargetX,
                TargetY = ep.TargetY
            }),
            HeroProjectiles = gameResult.HeroProjectiles.Select(hp => new
            {
                Id = hp.Id,
                X = hp.X,
                Y = hp.Y,
                TargetX = hp.TargetX,
                TargetY = hp.TargetY,
                IsAbilityShot = hp.IsAbilityShot
            }),
            Stats = new
            {
                LastHits = gameResult.LastHits,
                SkillshotsHit = gameResult.SkillshotsHit,
                SkillshotsDodged = gameResult.SkillshotsDodged,
                DamageTaken = gameResult.DamageTaken,
                Deaths = session.Deaths,
                TotalLastHits = session.SuccessfulLastHits,
                TotalMinionDeaths = session.TotalMinionDeaths,
                TotalSkillshotsFired = session.TotalSkillshotsFired,
                TotalSkillshotsDodged = session.SkillshotsDodged,
                EnemiesKilled = session.EnemiesKilled
            }
        };

        await hubContext.Clients.Group(sessionId.ToString())
            .SendAsync("GameState", stateDto);
    }

    /// <summary>
    /// Broadcast coach advice to all clients in a session.
    /// </summary>
    public static async Task BroadcastCoachAdvice(
        IHubContext<GameHub> hubContext,
        Guid sessionId,
        CoachTickResult coachResult)
    {
        if (coachResult.Advice != null)
        {
            await hubContext.Clients.Group(sessionId.ToString())
                .SendAsync("CoachAdvice", new
                {
                    Advice = coachResult.Advice.Advice,
                    Reason = coachResult.Advice.Reason,
                    Priority = coachResult.Advice.Priority.ToString(),
                    Timestamp = coachResult.Advice.Timestamp
                });
        }
    }

    /// <summary>
    /// Broadcast metrics update to all clients in a session.
    /// </summary>
    public static async Task BroadcastMetrics(
        IHubContext<GameHub> hubContext,
        Guid sessionId,
        CoachTickResult coachResult)
    {
        if (coachResult.Metrics != null)
        {
            await hubContext.Clients.Group(sessionId.ToString())
                .SendAsync("MetricsUpdate", new
                {
                    GameTime = coachResult.GameTime,
                    LastHitPercentage = coachResult.Metrics.LastHitPercentage,
                    DodgePercentage = coachResult.Metrics.DodgePercentage,
                    PositioningScore = coachResult.Metrics.PositioningScore,
                    OverallScore = coachResult.Metrics.OverallScore,
                    CurrentDrill = coachResult.CurrentDrill.ToString(),
                    CurrentDifficulty = coachResult.CurrentDifficulty.ToString()
                });
        }
    }

    /// <summary>
    /// Broadcast drill change notification.
    /// </summary>
    public static async Task BroadcastDrillChange(
        IHubContext<GameHub> hubContext,
        Guid sessionId,
        CoachTickResult coachResult)
    {
        if (coachResult.DrillChanged && coachResult.DrillRecommendation != null)
        {
            await hubContext.Clients.Group(sessionId.ToString())
                .SendAsync("DrillChanged", new
                {
                    NewDrill = coachResult.CurrentDrill.ToString(),
                    Reason = coachResult.DrillRecommendation.Reason,
                    Confidence = coachResult.DrillRecommendation.Confidence
                });
        }
    }

    /// <summary>
    /// Broadcast difficulty change notification.
    /// </summary>
    public static async Task BroadcastDifficultyChange(
        IHubContext<GameHub> hubContext,
        Guid sessionId,
        CoachTickResult coachResult)
    {
        if (coachResult.DifficultyChanged && coachResult.DifficultyAdjustment != null)
        {
            await hubContext.Clients.Group(sessionId.ToString())
                .SendAsync("DifficultyChanged", new
                {
                    NewLevel = coachResult.CurrentDifficulty.ToString(),
                    Direction = coachResult.DifficultyAdjustment.Direction,
                    Reason = coachResult.DifficultyAdjustment.Reason
                });
        }
    }

    /// <summary>
    /// Broadcast detailed decision log showing Sense → Think → Act → Learn cycle.
    /// This is the core of demonstrating how the AI Coach works.
    /// </summary>
    public static async Task BroadcastDecisionLog(
        IHubContext<GameHub> hubContext,
        Guid sessionId,
        CoachTickResult coachResult)
    {
        // Only broadcast on evaluations or significant events
        var hasEvent = coachResult.DrillChanged || coachResult.DifficultyChanged ||
                      coachResult.DetectedImprovement || coachResult.AdviceGiven;

        if (coachResult.Metrics == null && !hasEvent) return;

        await hubContext.Clients.Group(sessionId.ToString())
            .SendAsync("DecisionLog", new
            {
                Timestamp = DateTime.UtcNow,
                GameTime = coachResult.GameTime,

                // SENSE - What the agent observed
                Sense = new
                {
                    LastHitPct = coachResult.Metrics?.LastHitPercentage ?? 0,
                    DodgePct = coachResult.Metrics?.DodgePercentage ?? 0,
                    PositioningScore = coachResult.Metrics?.PositioningScore ?? 0,
                    HealthPct = coachResult.HeroHealthPercentage,
                    ActiveMinions = coachResult.ActiveMinions,
                    ActiveProjectiles = coachResult.ActiveProjectiles,
                    TotalMinionDeaths = coachResult.Metrics?.TotalMinionDeaths ?? 0,
                    TotalSkillshotsFired = coachResult.Metrics?.TotalSkillshotsFired ?? 0
                },

                // THINK - What decisions were made
                Think = new
                {
                    DrillDecision = coachResult.DrillRecommendation?.Reason ?? "No change",
                    DifficultyDecision = coachResult.DifficultyAdjustment?.Reason ?? "No change",
                    DrillChanged = coachResult.DrillChanged,
                    DifficultyChanged = coachResult.DifficultyChanged,
                    ConsecutiveGood = coachResult.ConsecutiveGoodEvaluations
                },

                // ACT - What actions were taken
                Act = new
                {
                    CurrentDrill = coachResult.CurrentDrill.ToString(),
                    CurrentDifficulty = coachResult.CurrentDifficulty.ToString(),
                    AdviceGiven = coachResult.AdviceGiven,
                    Advice = coachResult.Advice?.Advice ?? "",
                    AdviceReason = coachResult.Advice?.Reason ?? ""
                },

                // LEARN - How the agent is adapting
                Learn = new
                {
                    CurrentScore = coachResult.CurrentScore,
                    PreviousScore = coachResult.PreviousScore,
                    ScoreChange = coachResult.CurrentScore - coachResult.PreviousScore,
                    DetectedImprovement = coachResult.DetectedImprovement,
                    IterationsWithoutImprovement = coachResult.IterationsWithoutImprovement
                }
            });
    }

    // ========== HELPER METHODS ==========

    private static object MapGameState(GameState state, TrainingSession session)
    {
        return new
        {
            SessionId = state.SessionId,
            GameTime = state.GameTime,
            IsPaused = state.IsPaused,
            CurrentDrill = state.CurrentDrill.ToString(),
            Hero = new
            {
                X = state.Hero.Position.X,
                Y = state.Hero.Position.Y,
                HealthPercentage = state.Hero.HealthPercentage,
                CanAttack = state.Hero.CanAttack,
                CanUseAbility1 = state.Hero.CanUseAbility1,
                CanUseAbility2 = state.Hero.CanUseAbility2
            },
            Minions = state.Minions.Where(m => m.IsAlive).Select(m => new
            {
                Id = m.Id,
                X = m.Position.X,
                Y = m.Position.Y,
                HealthPercentage = m.HealthPercentage,
                IsLastHittable = m.IsLastHittable(state.Hero.AttackDamage)
            }),
            Projectiles = state.Projectiles.Where(p => p.IsActive).Select(p => new
            {
                Id = p.Id,
                X = p.X,
                Y = p.Y,
                VelocityX = p.VelocityX,
                VelocityY = p.VelocityY,
                Width = p.Width
            }),
            Stats = new
            {
                LastHitPercentage = session.LastHitPercentage,
                DodgePercentage = session.DodgePercentage,
                Deaths = session.Deaths,
                BestScore = session.BestScore
            }
        };
    }
}