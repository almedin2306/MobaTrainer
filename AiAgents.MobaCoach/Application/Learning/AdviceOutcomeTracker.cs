using AiAgents.MobaCoach.Domain.Entities;
using AiAgents.MobaCoach.Domain.Rules;

namespace AiAgents.MobaCoach.Application.Learning;

/// <summary>
/// Waits a few seconds after each advice, then judges it by what the player actually did.
/// </summary>
public class AdviceOutcomeTracker
{
    private readonly List<PendingAdvice> _pending = new();

    public bool IsPending(string adviceKey) => _pending.Any(p => p.Record.AdviceKey == adviceKey);

    public void Watch(CoachAdvice record, AdviceTarget target, GameState state, TrainingSession session) =>
        _pending.Add(new PendingAdvice(record, target, Snapshot.Take(state, session)));

    /// <summary>
    /// Judge all advice that is old enough. Undecided advice is dropped without being counted.
    /// </summary>
    public List<AdviceOutcome> CollectOutcomes(GameState state, TrainingSession session)
    {
        var outcomes = new List<AdviceOutcome>();
        var now = Snapshot.Take(state, session);

        foreach (var p in _pending.Where(p => now.Time - p.Before.Time >= CoachingRules.AdviceOutcomeDelay).ToList())
        {
            _pending.Remove(p);
            p.Record.WasEffective = Judge(p.Target, p.Before, now);
            p.Record.NeedsSave = true;

            if (p.Record.WasEffective is { } effective)
            {
                outcomes.Add(new AdviceOutcome(p.Record.AdviceKey, effective));
            }
        }

        return outcomes;
    }

    private static bool? Judge(AdviceTarget target, Snapshot before, Snapshot now)
    {
        var lastHits = now.LastHits - before.LastHits;
        var missed = now.MinionDeaths - before.MinionDeaths - lastHits;
        var dodged = now.Dodged - before.Dodged;
        var hit = now.Skillshots - before.Skillshots - dodged;

        return target switch
        {
            AdviceTarget.LastHit => lastHits + missed == 0 ? null : lastHits > 0,
            AdviceTarget.Dodge => dodged + hit == 0 ? null : hit == 0,
            AdviceTarget.Survival => now.Damage == before.Damage && now.Deaths == before.Deaths,
            AdviceTarget.Positioning =>
                now.Positioning - before.Positioning >= CoachingRules.SignificantImprovementThreshold
                || now.Positioning >= CoachingRules.PositioningTargetThreshold,
            _ => null
        };
    }

    private record PendingAdvice(CoachAdvice Record, AdviceTarget Target, Snapshot Before);

    private readonly record struct Snapshot(
        double Time, int LastHits, int MinionDeaths, int Dodged, int Skillshots, int Damage, int Deaths, double Positioning)
    {
        public static Snapshot Take(GameState state, TrainingSession s) => new(
            state.GameTime, s.SuccessfulLastHits, s.TotalMinionDeaths, s.SkillshotsDodged,
            s.TotalSkillshotsFired, s.TotalDamageTaken, s.Deaths, state.SmoothedPositioning);
    }
}
