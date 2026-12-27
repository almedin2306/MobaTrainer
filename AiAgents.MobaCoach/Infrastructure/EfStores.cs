using Microsoft.EntityFrameworkCore;
using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Enums;

namespace AiAgents.MobaCoach.Infrastructure;

/// <summary>
/// Stores sessions with EF Core. Live sessions are edited in memory, so every call uses a fresh context.
/// </summary>
public class EfSessionStore : ISessionStore
{
    private readonly IDbContextFactory<MobaCoachDbContext> _factory;

    public EfSessionStore(IDbContextFactory<MobaCoachDbContext> factory) => _factory = factory;

    public async Task AddAsync(TrainingSession session, CancellationToken ct)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        db.Sessions.Add(session);
        await db.SaveChangesAsync(ct);
    }

    public async Task SaveAsync(TrainingSession session, CancellationToken ct)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);

        // Attach marks rows without a key as new and all others as unchanged,
        // so only the session row, new rows and changed advice are written
        db.Attach(session);
        db.Entry(session).State = EntityState.Modified;

        var changed = session.AdviceHistory.Where(a => a.NeedsSave).ToList();
        foreach (var advice in changed.Where(a => a.Id != 0))
        {
            db.Entry(advice).Property(a => a.WasEffective).IsModified = true;
        }

        await db.SaveChangesAsync(ct);
        foreach (var advice in changed) advice.NeedsSave = false;
    }

    public async Task<TrainingSession?> GetAsync(Guid sessionId, CancellationToken ct)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.Sessions.AsNoTracking().AsSplitQuery()
            .Include(s => s.MetricsHistory)
            .Include(s => s.AdviceHistory)
            .FirstOrDefaultAsync(s => s.Id == sessionId, ct);
    }

    public async Task<List<TrainingSession>> GetRecentAsync(string playerId, int limit, CancellationToken ct)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.Sessions.AsNoTracking()
            .Where(s => s.PlayerId == playerId && s.Status == SessionStatus.Completed)
            .OrderByDescending(s => s.CreatedAt)
            .Take(limit)
            .ToListAsync(ct);
    }

    public async Task<int> CancelUnfinishedAsync(CancellationToken ct)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.Sessions
            .Where(s => s.Status == SessionStatus.Initializing
                        || s.Status == SessionStatus.Active
                        || s.Status == SessionStatus.Paused)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.Status, SessionStatus.Cancelled), ct);
    }
}

/// <summary>
/// Stores what the coach has learned about each player
/// </summary>
public class EfAdviceStatsStore : IAdviceStatsStore
{
    private readonly IDbContextFactory<MobaCoachDbContext> _factory;

    public EfAdviceStatsStore(IDbContextFactory<MobaCoachDbContext> factory) => _factory = factory;

    public async Task<List<AdviceEffectiveness>> LoadAsync(string playerId, CancellationToken ct)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.AdviceEffectiveness.AsNoTracking().Where(a => a.PlayerId == playerId).ToListAsync(ct);
    }

    public async Task AddAsync(IReadOnlyCollection<AdviceEffectiveness> observations, CancellationToken ct)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Let the database add up. Reading first would lose counts when two sessions of a player save together
        foreach (var o in observations)
        {
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO AdviceEffectiveness (PlayerId, AdviceKey, TimesGiven, TimesEffective)
                VALUES ({o.PlayerId}, {o.AdviceKey}, {o.TimesGiven}, {o.TimesEffective})
                ON CONFLICT (PlayerId, AdviceKey) DO UPDATE SET
                    TimesGiven = TimesGiven + excluded.TimesGiven,
                    TimesEffective = TimesEffective + excluded.TimesEffective
                """, ct);
        }

        await transaction.CommitAsync(ct);
    }

    public async Task ClearAsync(string playerId, CancellationToken ct)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        await db.AdviceEffectiveness.Where(a => a.PlayerId == playerId).ExecuteDeleteAsync(ct);
    }
}
