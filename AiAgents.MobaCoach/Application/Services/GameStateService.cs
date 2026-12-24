using System.Collections.Concurrent;
using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Enums;

namespace AiAgents.MobaCoach.Application.Services;

/// <summary>
/// Service for managing transient game state (in-memory).
/// Game state is not persisted - only session data is stored in DB.
/// </summary>
public class GameStateService : IGameStateService
{
    private readonly ConcurrentDictionary<Guid, GameState> _states = new();

    public GameState? GetState(Guid sessionId)
    {
        return _states.TryGetValue(sessionId, out var state) ? state : null;
    }

    public GameState CreateState(Guid sessionId, DifficultyLevel difficulty)
    {
        var state = GameState.CreateNew(sessionId, difficulty);
        _states[sessionId] = state;
        return state;
    }

    public void RemoveState(Guid sessionId)
    {
        _states.TryRemove(sessionId, out _);
    }
}