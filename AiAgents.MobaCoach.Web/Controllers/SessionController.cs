using Microsoft.AspNetCore.Mvc;
using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Application.Runners;
using AiAgents.MobaCoach.Application.Services;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Enums;

namespace AiAgents.MobaCoach.Web.Controllers;

/// <summary>
/// REST API controller for managing training sessions.
/// This is a THIN controller - no business logic here, only HTTP transport.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class SessionController : ControllerBase
{
    private readonly ISessionService _sessionService;
    private readonly IGameStateService _gameStateService;
    private readonly CoachAgentRunner _coachRunner;
    private readonly GameTickRunner _gameRunner;
    private readonly ILogger<SessionController> _logger;

    public SessionController(
        ISessionService sessionService,
        IGameStateService gameStateService,
        CoachAgentRunner coachRunner,
        GameTickRunner gameRunner,
        ILogger<SessionController> logger)
    {
        _sessionService = sessionService;
        _gameStateService = gameStateService;
        _coachRunner = coachRunner;
        _gameRunner = gameRunner;
        _logger = logger;
    }

    /// <summary>
    /// Create a new training session.
    /// POST /api/session
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<SessionResponse>> CreateSession(
        [FromBody] CreateSessionRequest request,
        CancellationToken ct)
    {
        var playerId = request.PlayerId ?? "default";

        _logger.LogInformation("Creating new session for player {PlayerId}", playerId);

        var session = await _sessionService.CreateSessionAsync(playerId, ct);

        // Create game state for this session
        _gameStateService.CreateState(session.Id, session.DifficultyLevel);

        return Ok(new SessionResponse
        {
            SessionId = session.Id,
            PlayerId = session.PlayerId,
            Status = session.Status.ToString(),
            CurrentDrill = session.CurrentDrill.ToString(),
            DifficultyLevel = session.DifficultyLevel.ToString(),
            CreatedAt = session.CreatedAt
        });
    }

    /// <summary>
    /// Get session details by ID.
    /// GET /api/session/{id}
    /// </summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<SessionResponse>> GetSession(Guid id, CancellationToken ct)
    {
        var session = await _sessionService.GetSessionAsync(id, ct);

        if (session == null)
        {
            return NotFound(new { message = "Session not found" });
        }

        return Ok(MapToResponse(session));
    }

    /// <summary>
    /// Start a training session.
    /// POST /api/session/{id}/start
    /// </summary>
    [HttpPost("{id:guid}/start")]
    public async Task<ActionResult<SessionResponse>> StartSession(Guid id, CancellationToken ct)
    {
        var session = await _sessionService.GetSessionAsync(id, ct);

        if (session == null)
        {
            return NotFound(new { message = "Session not found" });
        }

        if (session.Status == SessionStatus.Active)
        {
            return BadRequest(new { message = "Session is already active" });
        }

        // Start the session
        session.Start();
        session.CurrentDrill = DrillType.Combined; // Start with combined drill (minions + skillshots)
        await _sessionService.UpdateSessionAsync(session, ct);

        // Configure runners for this session
        _coachRunner.SetActiveSession(session.Id);
        _gameRunner.SetActiveSession(session.Id);

        // Update game state
        var state = _gameStateService.GetState(session.Id);
        if (state != null)
        {
            state.CurrentDrill = session.CurrentDrill;
            state.IsPaused = false;
        }

        _logger.LogInformation("Session {SessionId} started", id);

        return Ok(MapToResponse(session));
    }

    /// <summary>
    /// Stop/end a training session.
    /// POST /api/session/{id}/stop
    /// </summary>
    [HttpPost("{id:guid}/stop")]
    public async Task<ActionResult<SessionResponse>> StopSession(Guid id, CancellationToken ct)
    {
        var session = await _sessionService.GetSessionAsync(id, ct);

        if (session == null)
        {
            return NotFound(new { message = "Session not found" });
        }

        // End the session
        session.End();
        await _sessionService.UpdateSessionAsync(session, ct);

        // Clean up game state
        _gameStateService.RemoveState(session.Id);

        _logger.LogInformation("Session {SessionId} stopped", id);

        return Ok(MapToResponse(session));
    }

    /// <summary>
    /// Pause a training session.
    /// POST /api/session/{id}/pause
    /// </summary>
    [HttpPost("{id:guid}/pause")]
    public async Task<ActionResult<SessionResponse>> PauseSession(Guid id, CancellationToken ct)
    {
        var session = await _sessionService.GetSessionAsync(id, ct);

        if (session == null)
        {
            return NotFound(new { message = "Session not found" });
        }

        session.Pause();
        await _sessionService.UpdateSessionAsync(session, ct);

        var state = _gameStateService.GetState(session.Id);
        if (state != null)
        {
            state.IsPaused = true;
        }

        return Ok(MapToResponse(session));
    }

    /// <summary>
    /// Resume a paused session.
    /// POST /api/session/{id}/resume
    /// </summary>
    [HttpPost("{id:guid}/resume")]
    public async Task<ActionResult<SessionResponse>> ResumeSession(Guid id, CancellationToken ct)
    {
        var session = await _sessionService.GetSessionAsync(id, ct);

        if (session == null)
        {
            return NotFound(new { message = "Session not found" });
        }

        session.Resume();
        await _sessionService.UpdateSessionAsync(session, ct);

        var state = _gameStateService.GetState(session.Id);
        if (state != null)
        {
            state.IsPaused = false;
        }

        return Ok(MapToResponse(session));
    }

    /// <summary>
    /// Get current metrics for a session.
    /// GET /api/session/{id}/metrics
    /// </summary>
    [HttpGet("{id:guid}/metrics")]
    public async Task<ActionResult<MetricsResponse>> GetMetrics(Guid id, CancellationToken ct)
    {
        var session = await _sessionService.GetSessionAsync(id, ct);

        if (session == null)
        {
            return NotFound(new { message = "Session not found" });
        }

        return Ok(new MetricsResponse
        {
            SessionId = session.Id,
            GameTimeSeconds = session.GameTimeSeconds,
            LastHitPercentage = session.LastHitPercentage,
            DodgePercentage = session.DodgePercentage,
            CsPerMinute = session.CsPerMinute,
            TotalDamageTaken = session.TotalDamageTaken,
            Deaths = session.Deaths,
            BestScore = session.BestScore,
            DifficultyAdjustments = session.DifficultyAdjustments,
            DrillChanges = session.DrillChanges,
            AdviceGiven = session.AdviceGiven
        });
    }

    /// <summary>
    /// Get metrics history for a session (for graphing).
    /// GET /api/session/{id}/history
    /// </summary>
    [HttpGet("{id:guid}/history")]
    public async Task<ActionResult<List<MetricsSnapshot>>> GetHistory(Guid id, CancellationToken ct)
    {
        var session = await _sessionService.GetSessionAsync(id, ct);

        if (session == null)
        {
            return NotFound(new { message = "Session not found" });
        }

        return Ok(session.MetricsHistory);
    }

    /// <summary>
    /// Get all sessions for a player.
    /// GET /api/session/player/{playerId}
    /// </summary>
    [HttpGet("player/{playerId}")]
    public async Task<ActionResult<List<SessionResponse>>> GetPlayerSessions(
        string playerId,
        CancellationToken ct)
    {
        var sessions = await ((SessionService)_sessionService)
            .GetPlayerSessionsAsync(playerId, 10, ct);

        return Ok(sessions.Select(MapToResponse).ToList());
    }

    /// <summary>
    /// Get player statistics.
    /// GET /api/session/player/{playerId}/stats
    /// </summary>
    [HttpGet("player/{playerId}/stats")]
    public async Task<ActionResult<PlayerStats>> GetPlayerStats(
        string playerId,
        CancellationToken ct)
    {
        var stats = await ((SessionService)_sessionService)
            .GetPlayerStatsAsync(playerId, ct);

        return Ok(stats);
    }

    private static SessionResponse MapToResponse(TrainingSession session)
    {
        return new SessionResponse
        {
            SessionId = session.Id,
            PlayerId = session.PlayerId,
            Status = session.Status.ToString(),
            CurrentDrill = session.CurrentDrill.ToString(),
            DifficultyLevel = session.DifficultyLevel.ToString(),
            CreatedAt = session.CreatedAt,
            StartedAt = session.StartedAt,
            EndedAt = session.EndedAt,
            GameTimeSeconds = session.GameTimeSeconds,
            LastHitPercentage = session.LastHitPercentage,
            DodgePercentage = session.DodgePercentage,
            BestScore = session.BestScore
        };
    }
}

// ========== REQUEST/RESPONSE DTOs ==========

public record CreateSessionRequest
{
    public string? PlayerId { get; init; }
    public string? InitialDrill { get; init; }
}

public record SessionResponse
{
    public Guid SessionId { get; init; }
    public string PlayerId { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string CurrentDrill { get; init; } = string.Empty;
    public string DifficultyLevel { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
    public DateTime? StartedAt { get; init; }
    public DateTime? EndedAt { get; init; }
    public double GameTimeSeconds { get; init; }
    public double LastHitPercentage { get; init; }
    public double DodgePercentage { get; init; }
    public double BestScore { get; init; }
}

public record MetricsResponse
{
    public Guid SessionId { get; init; }
    public double GameTimeSeconds { get; init; }
    public double LastHitPercentage { get; init; }
    public double DodgePercentage { get; init; }
    public double CsPerMinute { get; init; }
    public int TotalDamageTaken { get; init; }
    public int Deaths { get; init; }
    public double BestScore { get; init; }
    public int DifficultyAdjustments { get; init; }
    public int DrillChanges { get; init; }
    public int AdviceGiven { get; init; }
}