# MOBA Trainer

A small web game for practising MOBA mechanics (last-hitting, dodging, positioning) with an AI coach.
The coach watches how you play, gives advice, chooses the drill, adjusts the difficulty, and learns
which advice actually helps you.

## Run it

You need the .NET 8 SDK (or newer, with the .NET 8 runtime).

```bash
cd AiAgents.MobaCoach.Web
dotnet run
```

Open http://localhost:5000, enter a name, then choose **Create Session** and **Start Training**.
Health recovers in the green safe zone after 4 seconds without being hit.
**Watch AI Play** lets the trained agent play while the coach comments.

The SQLite database `mobacoach.db` is created or upgraded automatically at startup.

## How it works

| Project | Contents |
| --- | --- |
| `AiAgents.Core` | Generic agent framework: `SoftwareAgent` runs Sense → Think → Act → Learn |
| `AiAgents.MobaCoach` | Domain (entities, rules), Application (agents, learning, simulation, sessions), Infrastructure (EF Core) |
| `AiAgents.MobaCoach.Web` | Thin host: REST, SignalR, game loop, single-page UI |
| `AiAgents.MobaCoach.Training` | Trains and evaluates the dodge policy |
| `AiAgents.MobaCoach.Tests` | Unit, simulation and web tests |
| `Python/rl_dodge_trainer` | Optional PPO experiment, not used by the game |

The game advances every 100 ms (`GameEngine`), the coach thinks every 500 ms (`CoachAgentRunner`):

1. **Sense**: metrics over the last 10 minions and 10 skillshots, plus the results of earlier advice.
2. **Think**: every 15 s, reconsider the drill and difficulty (details below). Rules propose advice that fits the
   situation; the one with the highest utility (priority + learned effectiveness) wins.
3. **Act**: show the advice, change the drill or the difficulty.
4. **Learn**: 5 s after each piece of advice, check whether it helped, and remember that per player.

Drills and levels change calmly:

- A drill lasts at least 60 s, except the opening one, which only shows what you need.
- You start at the level where your last finished session ended ("Watch AI" always starts at Beginner).
- The level drops after two bad evaluations in a row.
- It rises after two good ones, or four to six if that level was too hard earlier in the session.

## What is learned

**Which advice helps you** (online, no training step). Each kind of advice has an estimated success rate,
the mean of a Beta distribution. It is stored in the database and carries over between sessions.
"Helped" means a good result followed the advice. That is a correlation, not proof that the advice caused it.
**Forget what works for me** resets this for the shown player.

**How to dodge** (reinforcement learning, trained in advance). Tabular Q-learning on the real game engine.
The policy is embedded as `Application/Learning/dodge-policy.json`. It gives the coach its dodge directions
and plays in "Watch AI" mode.

Retrain only after changing dodge physics, difficulty settings or `DodgeStateEncoder` (takes seconds):

```bash
cd AiAgents.MobaCoach.Training
dotnet run -c Release -- train ../AiAgents.MobaCoach/Application/Learning/dodge-policy.json
dotnet run -c Release    # only compare the shipped policy with the baselines
```

Dodge rate on unseen games, 3000 skillshots per cell:

| Policy | Beginner | Intermediate | Advanced | Expert | Master |
| --- | --- | --- | --- | --- | --- |
| Stand still | 0% | 0% | 0% | 0% | 0% |
| Random | 58% | 59% | 38% | 40% | 15% |
| Original direction rule | 100% | 100% | 100% | 93% | 85% |
| Q-learning | 100% | 100% | 100% | 100% | 100% |

These are bots with instant reactions. A simulated person who only follows the coach, with a 0.4 s delay,
dodges at least 95% up to Expert. On Master, skillshots are too fast for advice to arrive in time.

## Tests

```bash
dotnet test
```

## Database changes

```bash
dotnet tool restore
dotnet tool run dotnet-ef migrations add <Name> -p AiAgents.MobaCoach -s AiAgents.MobaCoach -o Infrastructure/Migrations
```
