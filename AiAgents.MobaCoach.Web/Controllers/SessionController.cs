using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Application.Sessions;
using AiAgents.MobaCoach.Domain.Entities;

namespace AiAgents.MobaCoach.Web.Controllers;

/// <summary>
/// REST API for the life cycle of a training session. All rules live in SessionCoordinator.
/// </summary>
[ApiController]
[Route("api/session")]
public class SessionController : ControllerBase
{
    private readonly SessionCoordinator _coordinator;
    private readonly LiveSessionRegistry _registry;
    private readonly ISessionStore _store;

    public SessionController(SessionCoordinator coordinator, LiveSessionRegistry registry, ISessionStore store)
    {
        _coordinator = coordinator;
        _registry = registry;
        _store = store;
    }

    [HttpPost]
    public async Task<ActionResult<SessionResponse>> Create(CreateSessionRequest request, CancellationToken ct)
    {
        var playerId = string.IsNullOrWhiteSpace(request.PlayerId) ? "default" : request.PlayerId.Trim();

        if (playerId == SessionCoordinator.BotPlayerId)
        {
            return BadRequest(new { message = "This player name is reserved" });
        }

        var live = await _coordinator.CreateAsync(playerId, request.WatchAi, ct);
        return SessionResponse.From(live.Session);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<SessionResponse>> Get(Guid id, CancellationToken ct)
    {
        var session = _registry.Find(id)?.Session ?? await _store.GetAsync(id, ct);
        return session == null ? NotFound(new { message = "Session not found" }) : SessionResponse.From(session);
    }

    [HttpPost("{id:guid}/start")]
    public Task<ActionResult<SessionResponse>> Start(Guid id, CancellationToken ct) =>
        ChangeAsync(id, live => _coordinator.StartAsync(live, ct));

    [HttpPost("{id:guid}/pause")]
    public Task<ActionResult<SessionResponse>> Pause(Guid id, CancellationToken ct) =>
        ChangeAsync(id, live => _coordinator.PauseAsync(live, ct));

    [HttpPost("{id:guid}/resume")]
    public Task<ActionResult<SessionResponse>> Resume(Guid id, CancellationToken ct) =>
        ChangeAsync(id, live => _coordinator.ResumeAsync(live, ct));

    [HttpPost("{id:guid}/stop")]
    public Task<ActionResult<SessionResponse>> Stop(Guid id, CancellationToken ct) =>
        ChangeAsync(id, async live =>
        {
            await _coordinator.StopAsync(live, ct);
            return true;
        });

    private async Task<ActionResult<SessionResponse>> ChangeAsync(Guid id, Func<LiveSession, Task<bool>> change)
    {
        var live = _registry.Find(id);
        if (live == null) return NotFound(new { message = "Session is not running" });

        return await change(live)
            ? SessionResponse.From(live.Session)
            : Conflict(new { message = $"Not possible while the session is {live.Session.Status}" });
    }
}

/// <summary>
/// Progress of one player across sessions
/// </summary>
[ApiController]
[Route("api/player")] // The name is a query parameter because it may contain any character, even "/"
public class PlayerController : ControllerBase
{
    private readonly ISessionStore _sessions;
    private readonly IAdviceStatsStore _adviceStats;
    private readonly SessionCoordinator _coordinator;

    public PlayerController(ISessionStore sessions, IAdviceStatsStore adviceStats, SessionCoordinator coordinator)
    {
        _sessions = sessions;
        _adviceStats = adviceStats;
        _coordinator = coordinator;
    }

    [HttpGet("progress")]
    public async Task<ActionResult<PlayerProgressResponse>> GetProgress(string playerId, CancellationToken ct) =>
        new PlayerProgressResponse(
            (await _sessions.GetRecentAsync(playerId, 10, ct)).Select(SessionResponse.From).ToList(),
            (await _adviceStats.LoadAsync(playerId, ct))
                .OrderByDescending(a => a.EffectivenessRate)
                .Select(a => new LearnedAdvice(a.AdviceKey, a.TimesGiven, a.TimesEffective, a.EffectivenessRate))
                .ToList());

    /// <summary>
    /// Make the coach forget what it learned about this player
    /// </summary>
    [HttpDelete("learning")]
    public async Task<IActionResult> ResetLearning(string playerId, CancellationToken ct)
    {
        await _coordinator.ForgetPlayerAsync(playerId, ct);
        return NoContent();
    }
}

// ========== DTOs ==========

public record CreateSessionRequest
{
    [StringLength(100)]
    public string? PlayerId { get; init; }

    /// <summary>
    /// Let the trained AI play while the coach comments
    /// </summary>
    public bool WatchAi { get; init; }
}

public record LearnedAdvice(string AdviceKey, int TimesGiven, int TimesEffective, double EffectivenessRate);

public record PlayerProgressResponse(List<SessionResponse> Sessions, List<LearnedAdvice> Learned);

public record SessionResponse
{
    public Guid SessionId { get; init; }
    public string PlayerId { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string CurrentDrill { get; init; } = string.Empty;
    public string DifficultyLevel { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
    public DateTime? EndedAt { get; init; }
    public double GameTimeSeconds { get; init; }
    public double? LastHitPercentage { get; init; } // null = there was nothing to measure
    public double? DodgePercentage { get; init; }
    public double CsPerMinute { get; init; }
    public int Deaths { get; init; }
    public double BestScore { get; init; }

    public static SessionResponse From(TrainingSession s) => new()
    {
        SessionId = s.Id,
        PlayerId = s.PlayerId,
        Status = s.Status.ToString(),
        CurrentDrill = s.CurrentDrill.ToString(),
        DifficultyLevel = s.DifficultyLevel.ToString(),
        CreatedAt = s.CreatedAt,
        EndedAt = s.EndedAt,
        GameTimeSeconds = s.GameTimeSeconds,
        LastHitPercentage = s.TotalMinionDeaths > 0 ? s.LastHitPercentage : null,
        DodgePercentage = s.TotalSkillshotsFired > 0 ? s.DodgePercentage : null,
        CsPerMinute = s.CsPerMinute,
        Deaths = s.Deaths,
        BestScore = s.BestScore
    };
}
