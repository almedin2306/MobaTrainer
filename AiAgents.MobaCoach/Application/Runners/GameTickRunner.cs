using System.Diagnostics;
using AiAgents.Core.Abstractions;
using AiAgents.MobaCoach.Application.DTOs;
using AiAgents.MobaCoach.Application.Simulation;
using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Enums;

namespace AiAgents.MobaCoach.Application.Runners;

/// <summary>
/// Advances the game of one training session by one tick and describes the result for the UI.
/// </summary>
public class GameTickRunner : IAgentRunner<GameTickResult>
{
    private readonly TrainingSession _session;
    private readonly GameState _state;
    private readonly SimulatedPlayer? _bot;

    /// <param name="bot">Plays instead of the user ("Watch AI" mode)</param>
    public GameTickRunner(TrainingSession session, GameState state, SimulatedPlayer? bot = null)
    {
        _session = session;
        _state = state;
        _bot = bot;
    }

    public bool IsActive { get; private set; } = true;

    private bool HasWork => IsActive && _session.Status == SessionStatus.Active && !_state.IsPaused;

    public Task<bool> HasWorkAsync(CancellationToken ct) => Task.FromResult(HasWork);

    public Task<GameTickResult?> StepAsync(CancellationToken ct)
    {
        if (!HasWork) return Task.FromResult<GameTickResult?>(null);

        var stopwatch = Stopwatch.StartNew();

        _bot?.Act(_state);
        GameEngine.Step(_state, _session);

        return Task.FromResult<GameTickResult?>(GameTickResult.From(_state, _session, stopwatch.Elapsed));
    }

    public void Stop() => IsActive = false;

    public void Resume() => IsActive = true;
}
