using System.Collections.Concurrent;
using AiAgents.MobaCoach.Application.Runners;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Enums;

namespace AiAgents.MobaCoach.Application.Sessions;

/// <summary>
/// A training session that is being played: its game, its agents, and the lock that guards them.
/// The game lives in memory; the database only receives a copy now and then.
/// </summary>
public class LiveSession
{
    public required TrainingSession Session { get; init; }
    public required GameState State { get; init; }
    public required GameTickRunner Game { get; init; }
    public required CoachAgentRunner Coach { get; init; }

    /// <summary>
    /// Hold this while reading or changing anything above. The game loop and web requests
    /// run on different threads. Player input goes through a thread-safe queue and needs no lock.
    /// </summary>
    public SemaphoreSlim Gate { get; } = new(1, 1);

    public long TickCounter { get; set; }

    public DateTime LastActivity { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// The tick being processed or sent. A slow connection delays only its own session.
    /// </summary>
    public Task CurrentTick { get; set; } = Task.CompletedTask;

    public bool IsRunning => Session.Status == SessionStatus.Active;
}

/// <summary>
/// All sessions currently in memory
/// </summary>
public class LiveSessionRegistry
{
    private readonly ConcurrentDictionary<Guid, LiveSession> _sessions = new();

    public IEnumerable<LiveSession> All => _sessions.Values;

    public LiveSession? Find(Guid id) => _sessions.GetValueOrDefault(id);

    public void Add(LiveSession session) => _sessions[session.Session.Id] = session;

    public void Remove(Guid id) => _sessions.TryRemove(id, out _);
}
