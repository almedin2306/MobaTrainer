using AiAgents.Core.Abstractions;
using AiAgents.MobaCoach.Application.Interfaces;
using AiAgents.MobaCoach.Domain.Entities;

namespace AiAgents.MobaCoach.Application.Learning;

/// <summary>
/// One piece of advice whose result is known
/// </summary>
public record AdviceOutcome(string AdviceKey, bool WasEffective);

/// <summary>
/// Learns which advice helps one particular player, and remembers it between sessions.
/// </summary>
public class AdviceLearner : IPersistentLearningComponent<AdviceOutcome>
{
    private const int MinimumExperience = 3;

    private readonly string _playerId;
    private readonly IAdviceStatsStore _store;
    private readonly Dictionary<string, AdviceEffectiveness> _stats = new();
    private readonly Dictionary<string, AdviceEffectiveness> _unsaved = new();

    public AdviceLearner(string playerId, IAdviceStatsStore store)
    {
        _playerId = playerId;
        _store = store;
    }

    public int ExperienceCount => _stats.Values.Sum(s => s.TimesGiven);

    public bool HasSufficientData => ExperienceCount >= MinimumExperience;

    public IReadOnlyCollection<AdviceEffectiveness> Stats => _stats.Values;

    /// <summary>
    /// Estimated chance that this advice helps the player (50% when nothing is known)
    /// </summary>
    public double GetEffectiveness(string adviceKey) =>
        _stats.TryGetValue(adviceKey, out var s) ? s.EffectivenessRate : 0.5;

    /// <summary>
    /// How long to wait before repeating advice: useful advice comes back sooner, useless advice later
    /// </summary>
    public double GetRepeatMultiplier(string adviceKey)
    {
        if (!_stats.TryGetValue(adviceKey, out var s) || s.TimesGiven < MinimumExperience) return 1.0;
        return s.EffectivenessRate switch
        {
            > 0.6 => 0.75,
            < 0.3 => 2.0,
            _ => 1.0
        };
    }

    public Task LearnFromExperienceAsync(AdviceOutcome experience, CancellationToken ct)
    {
        foreach (var target in new[] { _stats, _unsaved })
        {
            if (!target.TryGetValue(experience.AdviceKey, out var stats))
            {
                target[experience.AdviceKey] = stats = new AdviceEffectiveness
                {
                    PlayerId = _playerId,
                    AdviceKey = experience.AdviceKey
                };
            }

            stats.TimesGiven++;
            if (experience.WasEffective) stats.TimesEffective++;
        }

        return Task.CompletedTask;
    }

    public async Task LoadStateAsync(CancellationToken ct)
    {
        _stats.Clear();
        _unsaved.Clear();
        foreach (var s in await _store.LoadAsync(_playerId, ct)) _stats[s.AdviceKey] = s;
    }

    public async Task SaveStateAsync(CancellationToken ct)
    {
        if (_unsaved.Count == 0) return;

        // Only what is new gets added, so two sessions of the same player do not overwrite each other
        await _store.AddAsync(_unsaved.Values.ToList(), ct);
        _unsaved.Clear();
    }

    public async Task ResetAsync(CancellationToken ct)
    {
        await _store.ClearAsync(_playerId, ct);
        _stats.Clear();
        _unsaved.Clear();
    }
}
