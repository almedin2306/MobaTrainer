using Microsoft.EntityFrameworkCore;
using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Enums;
using AiAgents.MobaCoach.Infrastructure;

namespace AiAgents.MobaCoach.Application.Services;

/// <summary>
/// Service for managing training sessions with database persistence.
/// </summary>
public class SessionService : ISessionService
{
    private readonly MobaCoachDbContext _dbContext;

    public SessionService(MobaCoachDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<TrainingSession> CreateSessionAsync(string playerId, CancellationToken ct)
    {
        var session = new TrainingSession
        {
            Id = Guid.NewGuid(),
            PlayerId = playerId,
            CreatedAt = DateTime.UtcNow,
            Status = SessionStatus.Initializing,
            CurrentDrill = DrillType.LastHit,
            DifficultyLevel = DifficultyLevel.Beginner
        };

        _dbContext.Sessions.Add(session);
        await _dbContext.SaveChangesAsync(ct);

        return session;
    }

    public async Task<TrainingSession?> GetSessionAsync(Guid sessionId, CancellationToken ct)
    {
        return await _dbContext.Sessions
            .Include(s => s.MetricsHistory)
            .Include(s => s.AdviceHistory)
            .FirstOrDefaultAsync(s => s.Id == sessionId, ct);
    }

    public async Task UpdateSessionAsync(TrainingSession session, CancellationToken ct)
    {
        _dbContext.Sessions.Update(session);
        await _dbContext.SaveChangesAsync(ct);
    }

    public async Task<TrainingSession?> GetActiveSessionAsync(string playerId, CancellationToken ct)
    {
        return await _dbContext.Sessions
            .Include(s => s.MetricsHistory)
            .Include(s => s.AdviceHistory)
            .Where(s => s.PlayerId == playerId && s.Status == SessionStatus.Active)
            .OrderByDescending(s => s.CreatedAt)
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>
    /// Get all sessions for a player (for history view).
    /// </summary>
    public async Task<List<TrainingSession>> GetPlayerSessionsAsync(string playerId, int limit = 10, CancellationToken ct = default)
    {
        return await _dbContext.Sessions
            .Where(s => s.PlayerId == playerId)
            .OrderByDescending(s => s.CreatedAt)
            .Take(limit)
            .ToListAsync(ct);
    }

    /// <summary>
    /// Get session statistics for a player.
    /// </summary>
    public async Task<PlayerStats> GetPlayerStatsAsync(string playerId, CancellationToken ct)
    {
        var sessions = await _dbContext.Sessions
            .Where(s => s.PlayerId == playerId && s.Status == SessionStatus.Completed)
            .ToListAsync(ct);

        if (!sessions.Any())
        {
            return new PlayerStats { PlayerId = playerId };
        }

        return new PlayerStats
        {
            PlayerId = playerId,
            TotalSessions = sessions.Count,
            TotalPlayTime = TimeSpan.FromSeconds(sessions.Sum(s => s.GameTimeSeconds)),
            AverageLastHitPercentage = sessions.Average(s => s.LastHitPercentage),
            AverageDodgePercentage = sessions.Average(s => s.DodgePercentage),
            BestScore = sessions.Max(s => s.BestScore),
            TotalLastHits = sessions.Sum(s => s.SuccessfulLastHits),
            TotalSkillshotsDodged = sessions.Sum(s => s.SkillshotsDodged)
        };
    }
}

/// <summary>
/// Player statistics DTO.
/// </summary>
public record PlayerStats
{
    public string PlayerId { get; init; } = string.Empty;
    public int TotalSessions { get; init; }
    public TimeSpan TotalPlayTime { get; init; }
    public double AverageLastHitPercentage { get; init; }
    public double AverageDodgePercentage { get; init; }
    public double BestScore { get; init; }
    public int TotalLastHits { get; init; }
    public int TotalSkillshotsDodged { get; init; }
}