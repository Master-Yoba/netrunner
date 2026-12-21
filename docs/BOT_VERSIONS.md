# Bot versions: the evidence record

The running record of [the bot plan](BOT_PLAN.md): every policy version's evidence (regret, puzzles, lints, ladders) and
the reference costs every step is budgeted against. The entries up to 15 October 2026 belong to the search-first plan
([history/BOT_PLAN_SEARCH_FIRST.md](history/BOT_PLAN_SEARCH_FIRST.md)) and its steps
([history/BOT_PLAN_STEPS.md](history/BOT_PLAN_STEPS.md)); "plan section N" in them means that plan.

## Current state (at a glance)

Updated 13 December 2026 (full history below; newest entries are at the bottom of this file):

- **Default policies (frozen):** Corp **v35**, Runner **v37**.
- **Live constructible versions:** Corp v31, v34, v35; Runner v27, v28, v30, v32, v35, v37 (unshipped v38/v39
  candidates were pruned while keeping their records below).
- **Target pool:** Startup 2026 (`--content startup-2026`); harm guards on Core Battle Box and System Gateway.
- **Status:** [BOT_PLAN.md](BOT_PLAN.md) **concluded** on 13 December 2026 (N1–N5 complete); bot development is in
  maintenance mode. Future card sets follow [NEW_CARD_SET_PLAYBOOK.md](NEW_CARD_SET_PLAYBOOK.md).

## Reference costs

### S0.1: one ladder game and one planner decision (4 October 2026)

**Box:** the development VM, 14 vCPUs (QEMU virtual CPU), .NET SDK 10.0.401 building net8.0, Release CLI with the
official card data. Single-threaded: one game at a time, no other load. Corp v30 and Runner v26.

**Commands:**

```bash
engine-bench --profile-game --content gateway-elevation --profile standard --games 8 --rollout-roots 6 --rollout-samples 4
engine-bench --profile-game --content gateway-elevation --profile hard --games 8 --rollout-roots 6 --rollout-samples 4
engine-bench --profile-plan tests/Netrunner.Match.Tests/Fixtures/saved-games/strategy1-petty-cash --sequence 101 --profile hard --repeats 30 --rollout-samples 16
engine-bench --profile-plan tests/Netrunner.Match.Tests/Fixtures/saved-games/strategy1-match-point-draw --sequence 329 --profile hard --repeats 30 --rollout-samples 16
```

Each `--profile-game` run plays one untimed game first; each `--profile-plan` run makes 30 untimed choices first.
Without the warm-up, rollout steps measure about twice as slow (tier-0 JIT code).

**A ladder game, per action** (the Core Battle Box, seed 1, eight self-play games):

| Segment | Standard µs/action | Share | Hard µs/action | Share |
|---|---:|---:|---:|---:|
| Agent decision (`match.decide`) | 1,959 | 40.9% | 5,475 | 66.0% |
| of which the turn planner (`plan`) | 1,680 | 35.1% | 5,205 | 62.8% |
| Authoritative `GameEngine.Apply` | 692 | 14.5% | 683 | 8.2% |
| End-of-game replay verification | 669 | 14.0% | 670 | 8.1% |
| Both agents observing the new state (tracker update) | 572 | 12.0% | 550 | 6.6% |
| Per-action state round trip (`FullMatchRunner.cs:45`) | 537 | 11.2% | 539 | 6.5% |
| Both agents' observation builds | 213 | 4.5% | 220 | 2.6% |
| The deciding seat's observation build | 100 | 2.1% | 104 | 1.3% |
| End-of-game replay JSON round trip | 3 | 0.1% | 4 | 0.0% |
| **Total** | **4,785** | | **8,292** | |

8 Standard games were 4,879 actions in 23.3 s (610 actions, 2.9 s a game); 8 Hard games were 4,059 actions in 33.7 s
(507 actions, 4.2 s a game). The two checks S0.2 makes optional (the per-action round trip and the replay verification)
are **25% of a Standard game** and 15% of a Hard one. The largest cost after them that isn't the agent's decision is the
agents observing every new state (12%), mostly the tracker update.

**A planner decision** (Hard games above: 561 plans, 5,967 rollouts):

| Planner segment | Mean | Share of planning |
|---|---:|---:|
| A plan (one decision, 3–4 samples × width 3) | 37.7 ms | |
| Simulated `Apply`, per step | 121 µs | 51.0% |
| Observation build and read before a heuristic choice, per non-forced step | 215 µs | 33.3% |
| Heuristic choice, per non-forced step | 56 µs | 8.6% |
| Leaf (observation build and fitted evaluation), per rollout | 217 µs | 6.1% |
| Dealing a sample (`ObservationDeterminizer.Sample`, tracker pins) | 75 µs | 0.7% |

The observation step splits about evenly (4 Hard games, re-profiled after S0.3): `ObservationBuilder.Build` 113 µs and
`ObservationReader.Read` 124 µs, the read being the JSON round trip that decodes the observation into features; in
whole-game rollouts the build is 15.7% and the read 17.4% of a step, against 54.8% for simulated `Apply`.

A turn rollout is 14.9 simulated steps and 3.5 ms; 61% of its steps are forced and skip the observation. The heuristic
itself is under a tenth of planning: the cost of a rollout is the engine and the observation it reads, which is what
the rollout policy (plan 4.3, S0.4) targets. Simulated `Apply` here is 121 µs, not the 47 µs of Wave 3's engine bench:
these are Core Battle Box positions with the full card pool's behaviours, not random-legal ones.

At single recorded roots (warm):

| Root | Hard decision | Whole-game rollout from it |
|---|---:|---|
| `strategy1-petty-cash` #101, Corp turn action (early) | 35.1 ms | 792 steps, 230 ms (290 µs/step) |
| `strategy1-match-point-draw` #329, Runner turn action | 51.0 ms | 314 steps, 94.5 ms (301 µs/step) |

**Whole-game rollouts** (the planner's rollout choices for both sides, to the game's end, from 6 evenly spaced turn
starts of each profiled game, 4 samples each; every one finished):

| From | Rollouts | Mean steps | Mean time | Per step | Simulated `Apply` | Observation | Heuristic |
|---|---:|---:|---:|---:|---:|---:|---:|
| Standard games' turn starts | 188 | 261 | 63.7 ms | 244 µs | 58.6% | 31.8% | 9.3% |
| Hard games' turn starts | 188 | 316 | 77.3 ms | 245 µs | 55.1% | 33.2% | 11.4% |

**What this sizes:**

- **S0.2 (ladder speed).** Single-threaded, a Standard box game is 2.9 s, 2.2 s without the two checks. 2,000 games on
  12 workers is then about 6 minutes if the workers scale linearly; S0.2 measures the real wall time, since past ladders
  (about 9 minutes for 240 deals) suggest they don't.
- **S0.3 (budget scaling).** A Hard plan is 38 ms at 3–4 samples, so ×16 is about 0.6 s a plan and about 21 s of
  planning for the ×16 seat per game (about 35 plans a seat). ×1/×4/×16, 480 deals a pairing in both seats, is about
  60,000 CPU-seconds, about 1.4 hours on 12 workers at linear scaling: inside S0.3's two-hour limit, narrowly. Note: the
  profiles cap `plan-samples` at 16 (`CorpPolicyProfiles`, `RunnerPolicyProfiles`), and ×16 needs 48 to 64, so S0.3's
  diagnostic entrants must bypass that validation.
- **S1.2 (the teacher).** At about 75 ms a whole-game rollout from an average turn start (230 ms early in a game), 32
  samples × about 4 meaningful candidates is about 10 s a root, and 8,000 roots about 21 CPU-hours: about 1.8 hours on
  12 workers at linear scaling, inside S1.2's four hours. S0.4's rollout policy should cut the observation third of it.
- **S5 (Standard as a planner).** A Runner Hard decision at a mid-game root is already 51 ms at 4 × 3. Standard at
  8 × 4 is about 2.7 times the rollouts; it fits 50 ms p95 only if the rollout policy roughly triples the step rate,
  which the table above says is not possible from the observation alone (a third of the cost): the simulated `Apply`
  itself has to get cheaper, or Standard plans fewer samples than 8.

### S0.2: the fast ladder mode (4 October 2026)

`ai-ladder --verify-replays-every N` (default 8) checks every Nth game as it is played (the per-action save-and-reload
and the replay's verification) and plays the rest unchecked; every result carries its final state hash.

**Gate: identical game by game.** Core Battle Box, `--entrants standard-c29,standard --deals 240 --workers 12`, seed 1,
once with `--verify-replays-every 1` and once with 8:

| Mode | Games checked | Wall time (build excluded) | Games a second |
|---|---:|---:|---:|
| Every game checked (today's behaviour) | 960 | 577 s | 1.66 |
| Every 8th game checked | 120 | 396 s | 2.42 |

All 960 games are identical between the two (deal seed, winner, action count, capped flag and final state hash), and
so are the ratings and differences; no errors. The fast mode is 31% faster, about what S0.1's 25% of a game predicts
once the decisions of the slower Corp (v29 and v30 both plan) are counted.

**The target is missed.** A two-entrant deal is four games (both entrants in both seats, the self-play pairings
included), so 1,000 deals is 4,000 games, not the 2,000 the plan assumed, and at 2.42 games a second takes about 28
minutes. Ten minutes buys about 1,450 games: **about 360 two-entrant deals**. Later steps size their ladders by that.

**Why: the workers don't scale.** 24 deals (96 games), fast mode:

| Workers | Wall time | Speed-up |
|---|---:|---:|
| 1 | 236 s | 1.0× |
| 6 | 56.5 s | 4.2× |
| 12 | 50.5 s | 4.7× |
| 12, workstation GC (`DOTNET_gcServer=0`) | 103.2 s | 2.3× |
| 12, 256 MB gen 0 (`DOTNET_GCgen0size`) | 46.9 s | 5.0× |

Past six workers the box gains little (the full 240-deal run reached 5.9×, with less tail at the end of a batch). The
VM has 14 vCPUs sharing one 16 MB L3 and 9 GB of memory, so the likely limit is memory traffic, not the GC mode (the
workstation GC is twice as slow; a larger gen 0 gains 7%, within the noise of a 96-game run). The largest remaining
cost that isn't a decision is the agents reading every new state (S0.1: 12% of a game), and it is also the most
allocating: `ObservationReader.Read` decodes each observation by a JSON round trip and `Digest` hashes canonical JSON.
That is the agent's own work, so S0.2 leaves it; S0.4's thin view for rollouts is the first place to cut it, and the
same view would serve `OfflineAgent.Observe`.

### S0.3: budget scaling on the shipped leaf (4 October 2026)

Entrants `standard-x1`, `-x2`, `-x4` and `-x8`: Hard's planner at 1, 2, 4 and 8 times its samples (Corp 3 → 24 samples
of width 3 on set 4, dealing from the tracker and the Runner's list; Runner 4 → 32 samples of width 3 on set 3), each
against each in both seats on the Core Battle Box. S0.1's costs put the default run (×1, ×4, ×16 at 480 deals) at about
4.3 hours on this box, so the step's fallback ran: ×1 to ×8 at 240 deals, `--batch-deals 48 --stop-when-clear`.

```bash
scripts/ai-ladder.sh --content gateway-elevation --entrants standard-x1,standard-x2,standard-x4,standard-x8 \
  --deals 240 --batch-deals 48 --stop-when-clear --workers 12
```

3,840 games (no stop: no seat separated), no errors, none capped, 2.6 hours. Elo against the next smaller budget, with
the 95% interval:

| Seat | ×2 over ×1 | ×4 over ×2 | ×8 over ×4 | ×8 over ×1 |
|---|---|---|---|---|
| Corp | −8 [−39, 18] | −5 [−33, 21] | +3 [−23, 32] | −10 [−36, 15] |
| Runner | −18 [−52, 7] | +2 [−22, 28] | −1 [−30, 22] | −17 [−47, 8] |

**Reading: not monotone in either seat.** Eight times the samples is no stronger than one, for the Corp and for the
Runner alike; every point is at or below ×1. The plan expected the Corp's result and a weak gain for the Runner; there
is none. Runner Hard's 80 Elo over Standard therefore comes from planning at all (the rollout's view of the turn) and
not from a more accurate mean of it: what more samples sharpen is a leaf difference that carries no ranking signal,
scored as a raw log-odds term added to the heuristic's score. This is the plan's diagnosis (section 1.3) measured, and
it puts S4 (the leaf) ahead of any budget change; S5 starts from Standard's budget, not a higher one.

### S0.4: rollout cost, cut where the trace says (4 October 2026)

**The trace.** `dotnet-trace collect --profile dotnet-sampled-thread-time` over `engine-bench --profile-plan
strategy1-match-point-draw --sequence 329 --profile hard --repeats 60 --rollout-samples 32` (60 Runner Hard decisions
and 32 whole-game rollouts, 14.7 s), inclusive time:

| Function | Share of all time |
|---|---:|
| `GameEngine.ApplyCore` (simulated and the replay to the root) | 57.7% |
| `BehaviorCatalogFingerprint.ComputeDefinition` (under `MaterializeAbilityActionParameters`) | 16.3% |
| `ObservationReader.Read` | 13.7% |
| `ObservationBuilder.Build` (95% of it `BuildPublicState`) | 12.7% |
| `RunnerHeuristicPolicy.EvaluateDecision` (the agent's own heuristic, at the root and in rollouts) | about 10% |
| `BehaviorStaticModifierProjection.Sum` | 6.0% |
| `TurnFactsState` copies | 4.9% |

Within `ApplyCore`: `Advance` 62%, `ConsumeAction` 11%, `DeterministicHash.ForState` 8%,
`StateInvariantValidator.Validate` 7%, building the working state 8%. Within the read: JSON parsing 47%, JSON writing
35%, and the legal actions' own parameter round trip 13%.

**The changes**, both exact:

- `BehaviorCatalog.GetDefinitionFingerprint` computes each definition's fingerprint once (the catalog and its
  definitions are immutable); it was recomputed, a SHA-256 over a rebuilt string, for every issued ability action and
  behaviour frame.
- `ObservationReader` builds its decoding options once and decodes from UTF-8 bytes (about a tenth of a read: since
  .NET 7, copies of equal options already share their metadata, so the copy per call was cheaper than it looked).

**Costs after** (the same seeds and games as S0.1; the same action counts, 4,879 and 4,059):

| | S0.1 | S0.4 | Change |
|---|---:|---:|---:|
| A Hard plan | 37.7 ms | 33.2 ms | −12% |
| Simulated `Apply`, per step (Hard games) | 121 µs | 99 µs | −18% |
| Whole-game rollout from a Standard game's turn start | 63.7 ms | 53.8 ms | −16% |
| Whole-game rollout from a Hard game's turn start | 77.3 ms | 67.4 ms | −13% |
| Authoritative `Apply` (Standard games) | 692 µs | 648 µs | −6% |
| A Standard box game, per action | 4,785 µs | 4,505 µs | −6% |

**Gate: identical game by game.** The 240-deal box ladder of S0.2 (`standard-c29,standard`, every 8th game checked)
again: all 960 games identical to S0.2's fast-mode run (deal seed, winner, action count, final state hash), the same
ratings, no errors; 347 s against 396 s (−12%), so about 410 two-entrant deals now fit in 10 minutes.

**Shelved:** an exact direct observation-to-features mapper (at most the read's 14%, but a hand-written copy of the
serializer's semantics over some forty record types) and a thin state-to-features view. The rest of the engine's
simulation cost is step S5.0 of [BOT_PLAN_STEPS.md](history/BOT_PLAN_STEPS.md), before S5.1.

**For S1.2:** a whole-game rollout from an average turn start is now about 55 to 67 ms, so the teacher at 32 samples of
about 4 candidates is about 8 s a root, and 8,000 roots about 18 CPU-hours: at the 5.9× the box's 12 workers measured
in S0.2, about 3 hours, inside S1.2's four.

### S5.0: exact cost out of simulated `Apply` (9 October 2026)

**The trace** (`dotnet-trace` of `engine-bench --profile-plan` at S0.1's two roots, shares of the time under
`TurnPlanner.Simulate`). The plan's first item is already done: a simulated `Apply` neither hashes its state nor checks
its invariants (`ApplyMode.Simulation` returns before `StateInvariantValidator.Validate` and `DeterministicHash`), so
the costs the trace ranked were:

| Cost | Petty Cash #101 | Match Point draw #329 | The cut |
|---|---:|---:|---|
| `AddInstallActions`, of it `DeclaredHostedCreditSources` | 18%, 12% | 16%, 7% | find the few cards that declare a hosted-credit use before sorting every card and checking its activity |
| `WorkingState.Build` | 14–15% | 14–15% | the turn facts and sorted lists below |
| `TurnFactsState` copies | 8–9% | 8–9% | none: turn facts are deep-frozen when built, so a turn's history shares them |
| `MaterializeAbilityActionParameters` | 7.5% | 10% | the ability sources' cards looked up by id once, not a scan of every card per source |
| `BehaviorStaticModifierProjection.Sum` | 4% | 8.5% | the card's definition is checked for the modifier before its zone is found; no zone dictionary per call |

`FreezeSorted` also skips its sort when the list is already in order, which it is for almost every list a step rebuilds.
Every cut is exact: the same cards in the same order, the same values.

**What is left** (after the cuts, shares under `TurnPlanner.Simulate`): `WorkingState.Build` 11%,
`BehaviorFrameIdentity.Compute` 7–10% (a JSON serialization and a SHA-256 of a behaviour frame),
`ValidateBehaviorRuntimeFrame` 5–7% (mostly recomputing that identity), `BuildInstallPlanCore` 7–9% and
`MaterializeCatalogTriggers` 6–8%. The frame identity and its re-validation are the next cost, and dropping the
re-validation for simulated states is the same decision as trusting a simulated state's invariants: it is the user's,
not a step's, and is not taken here.

**Costs** (S0.1's four commands, the box, Release CLI, the machine otherwise idle; `dev` at 56e9ca5 against the cuts, each
twice, the mean of the two runs):

| Measure | Before | After | Change |
|---|---:|---:|---:|
| Simulated `Apply`, per step in a plan (Standard games) | 119 µs | 77 µs | −35% |
| Simulated `Apply`, per step in a plan (Hard games) | 93 µs | 59 µs | −36% |
| Whole-game rollout per step (Standard games' turn starts) | 206 µs | 161 µs | −22% |
| Whole-game rollout per step (Hard games' turn starts) | 220 µs | 169 µs | −23% |
| A Standard plan in a box game | 25.0 ms | 20.4 ms | −18% |
| A Hard plan in a box game | 33.3 ms | 25.9 ms | −22% |
| Hard decision, `strategy1-match-point-draw` #329 (Runner, mid-game) | 43.4 ms | 34.0 ms | −22% |
| Hard decision, `strategy1-petty-cash` #101 (Corp, early) | 23.4 ms | 22.6 ms | −3% |
| Authoritative `Apply` (Standard games) | 633 µs | 543 µs | −14% |
| A Standard box game, per action | 4,542 µs | 3,946 µs | −13% |
| A Hard box game, per action | 7,362 µs | 6,024 µs | −18% |

The early Corp root gains least: its plan's simulated steps are 75 µs against 88 µs, but there the observation build and
read (41% of the plan) and the heuristic are most of a step. A simulated step is now about 60 to 77 µs, against S0.1's
121 µs and S0.4's 99 µs.

**Gate: exact.**

- **The ladder:** the 240-deal box ladder (`--entrants standard-heuristic,standard --seed 1 --verify-replays-every 8`)
  before and after: all 960 games identical game by game (id, deal seed, score, action count, capped flag, final state
  hash), 120 replays verified in each, the same ratings; 563 s against 489 s (−13%, both with other work on the machine).
- **The fuzz** on every pool (`--games-per-pairing 8 --verify-replays-every 8`): official 24 games, Gateway 288,
  Elevation 1,152, Gateway–Elevation 288, the NSG core sets 2,592; every game ended, every eighth replay verified, no
  errors.

**For S5.1:** S0.1 put Standard at 8 samples × width 4 at about 2.7 times a Hard plan's rollouts; at the mid-game root
that is now about 92 ms against 117 ms, still about twice the 50 ms p95. The simulated step alone cannot close it:
it is now under half of a plan's time at most roots, next to the observation's build and read.

## The regret suite

### S1: the Core Battle Box suite (5 October 2026)

**Source.** 960 Standard box games, `scripts/ai-ladder.sh --content gateway-elevation --entrants standard-c29,standard
--deals 240 --save-games` (Runner v26 in every game, Corp v29 or v30). 190 MB of replays; the suite stores each game as
its deal and the index of every chosen action (`games.jsonl.gz`, 210 KB), checked against the game's final state hash.

**Roots** (`ai-regret roots`, 9.5 minutes on 12 workers): per game, 7 turn-action roots drawn from those whose two best
candidate groups (by the latest Standard heuristic) have equal priority and scores within 20%, and 2 run-choice roots.
Candidates are grouped by kind and parameters with card instances read as definitions, so copies of one card are one
choice; the heuristic's best 6 groups are labelled, and a version's choice outside them counts as unlabelled. A deal's
four games share positions until play diverges: 24% of the drawn roots repeated an earlier one, so `ai-regret dedupe`
keeps a position once and holds a deal out whole. **6,512 roots** (Runner 3,960, Corp 2,552; 1,443 held out), plus the
23 box findings of `data/ai/regret/findings.json` (`ai-regret findings`; the 5 NSG Core findings wait for an NSG suite).

**Teacher.** The latest Hard bot of the acting side, having watched the game: samples dealt from its tracker's pins and
the opponent's list, both sides playing the planner's rollout choices. Every candidate is played on the same samples: a
deal where one candidate cannot be played (a nested choice naming a card in a hidden zone the deal replaced) is dropped
for all of them and another dealt, up to twice the samples asked for, and a root with no such deal is left unlabelled
(the review of #101). Two findings were affected: `loop1-002#131` (a Corp trigger) and `loop2-006#140` (Muslihat's
search of the stack) now have 4 and 6 common play-outs instead of 3 against 32. Keeping the cards a viewer's own
pending choice names when the sampler deals is the fix at the root, in `ObservationSampler`, and is left for later.

| Horizon (8 samples, 180 roots) | Median standard error | Median gap, best two | Best tied | Time |
|---|---:|---:|---:|---:|
| Game's end | 0.164 | 0.000 | 64% | 128 s |
| 4 turns, then the leaf (set 4) | 0.059 | 0.023 | 17% | 51 s |

At 32 samples the game's-end horizon projects past S1.2's four hours on this box, and its labels are mostly ties, so
the suite uses the step's fallback: **32 samples, 4 turns then the leaf**. Labelling 8,554 roots took **2 h 6 min** on
12 workers (7,564 s).

**Noise floor** (200 roots labelled again with an independent seed): the two labellings pick different best groups at
**51%** of roots, with a median standard error of 0.031. The roots were drawn where the heuristic's top two are close,
so their best two are often level: the cost of a flip, the first labelling's best minus its value of the second's best,
is 0.018 on average (median 0, 90th percentile 0.061), against a mean spread of 0.084 between a root's best and worst
groups. Agreement therefore does not rank versions here; regret, compared paired on the same labels, does.

**Gate: the suite separates what the ladder could not.** Standard profile, all 6,512 roots, about 2 minutes a version on
12 workers. Paired differences of mean regret (first − second) over the roots both versions' choices are labelled at,
with 200-draw bootstrap intervals:

| Comparison | Regret difference | Ladder (240 deals, Elo) |
|---|---|---|
| Runner v24 − v25 | +0.0025 [0.0019, 0.0033] | v25 over v24: +6 [−28, 49] |
| Runner v24 − v26 | +0.0024 [0.0017, 0.0033] | |
| Runner v25 − v26 | −0.0001 [−0.0002, 0.0002] | v26 over v25: +3 [−35, 52] |
| Corp v28 − v29 | +0.0005 [−0.0002, 0.0012] | v29 over v28: +12 [−23, 54] |
| Corp v28 − v30 | +0.0013 [0.0004, 0.0024] | |
| Corp v29 − v30 | +0.0008 [0.0001, 0.0017] | v30 over v29: +50 [10, 96] |

Runner v24 against v25, which the ladder left unresolved, separates clearly, as do v24 against v26 and Corp v28 against
v30; and the suite agrees with the one change the ladder did resolve (Corp v30 over v29). Where the gains are: Runner
v25's over v24 in turn actions (regret 0.0469 → 0.0438), Corp v29's over v28 in run choices (0.0204 → 0.0192), Corp
v30's in turn actions (0.0354 → 0.0348). v26's self-flatline fixes are too rare to show at the suite's size (v25 and v26
are level).

| Version (Standard) | Regret, all | Turn | Run | Held out | Agreement | Unlabelled |
|---|---|---|---|---|---|---:|
| Runner v24 | 0.0402 [0.0385, 0.0419] | 0.0469 | 0.0110 | 0.0387 | 0.250 | 68 |
| Runner v25 | 0.0377 [0.0361, 0.0394] | 0.0438 | 0.0108 | 0.0351 | 0.259 | 41 |
| Runner v26 | 0.0380 [0.0365, 0.0398] | 0.0442 | 0.0108 | 0.0357 | 0.259 | 0 |
| Corp v28 | 0.0296 [0.0272, 0.0324] | 0.0354 | 0.0204 | 0.0270 | 0.332 | 88 |
| Corp v29 | 0.0292 [0.0265, 0.0319] | 0.0354 | 0.0192 | 0.0266 | 0.337 | 88 |
| Corp v30 | 0.0290 [0.0261, 0.0319] | 0.0348 | 0.0192 | 0.0259 | 0.333 | 0 |

**Bias to remember.** The labelled groups are the latest heuristic's best six, so the latest versions are never
unlabelled; an older version's unlabelled roots (likely its worse choices) drop out of its paired comparison, which
flatters the older version. The ordering above is therefore conservative.

**The first blunder list** (`ai-regret score --blunders 5`), the highest-regret roots of the current defaults. Most are
missed wins the 4-turn horizon sees and the one-step heuristic does not:

| Version | Root | Regret | Chose | Teacher's best |
|---|---|---:|---|---|
| Runner v26 | `…leo-glacier~…muslihat-00215#1295` | 0.75 | Run server:7 (0.25) | Play card 30012 on server:5176 (1.00), or run it (0.97) |
| Runner v26 | `…leo-glacier~…muslihat-00215#1263` | 0.61 | Gain 1 credit (0.39) | Run server:5176 (1.00) |
| Runner v26 | `…untaian-shell-game~…topan-00028#565` | 0.48 | Topan install ability (0.09) | Gain 1 credit (0.57) |
| Runner v26 | `…zwicky-supermodernism~…muslihat-00068#708` | 0.47 | Install card 30008 (0.05) | Play card 30011 (0.52) |
| Corp v30 | `…leo-glacier~…magdalene-00108#486` | 1.00 | Advance card 30069 (0.00) | Gain a credit or install ICE (1.00) |
| Corp v30 | `…zwicky-supermodernism~…topan-00223#305` | 1.00 | Install card (0.00) | Play card 35078 (1.00) |
| Corp v30 | `…nebula-fast-advance~…topan-00085#1011` | 0.94 | Pass priority (0.06) | Rez card 35082 (1.00) |
| Corp v30 | `…untaian-shell-game~…magdalene-00030#561` | 0.88 | Install 35051 in a new remote (0.13) | Install it in server:1516, or advance (1.00) |

## The puzzle suite

### S2: puzzle suite v2 (5 October 2026)

**Format** (`data/ai/puzzles/<pool>`): the regret suite's compact games and `puzzles.json`. A puzzle is a root (a game
and a sequence), a kind, one of the plan's ten categories, a split, and an acceptance:

- `decision`: the bot's choice must match one of `accept` (action kind and a subset of its parameters, card instances
  read as definitions) and none of `reject`. A negative control rejects the tempting action instead of naming the
  answer.
- `line`: the turn is played out from the root by both sides' production bots, and every predicate holds over the puzzle
  side's actions and the state at the turn's end (`installed`, `counters`, `credits`, `grip`, `successfulRun`, `action`,
  `before`, `precedes`, `first`).
- `nested`: the line is played to the first decision of the puzzle side where an action matches `at`, and the choice
  there is judged as a decision.

`ai-puzzles run` scores a set per category; `show`, `find` and `import` are the authoring aids (`show --teacher N`
prints the teacher's value of every choice at a root).

**Content.**

- The 28 saved-decision tests of loops 1 and 2 and strategy 1, as decision puzzles (23 box, 5 NSG Core), split `tuning`:
  the bots were fixed against them. Corp v26 with Runner v22 pass 1 of the 23 box puzzles; the defaults pass all 28.
- 26 **teacher-certified** box puzzles: regret suite roots where the best group led the next by 0.15 or more at 32
  samples, relabelled at 128 samples with an independent seed and kept where the lead held (0.15 or more, the best's
  standard error 0.04 or less; 54 of 95 held) and the accepted actions match no clearly worse group; capped at 8 a
  category. 14 are negative controls: the heuristic's first choice is clearly worse and is rejected. A third (10) is
  held out by a hash of the id.
- **Deferred findings the one-step teacher cannot judge** (none is made a puzzle). The teacher values a first action
  followed by the heuristic's play, so an action whose worth depends on the next click is undervalued whenever the
  heuristic misplays that click, and no horizon fixes it. Petty Cash as the turn's first action, at 23 lean-credit Corp
  turn starts: level with the best alternative or worse, by up to 0.23, at 64 samples and a 4-turn horizon; relabelled
  at 128 samples the sign does not move with the horizon (mean gap −0.023 at 4 turns, −0.027 at 8; 15 level, 8 behind,
  1 ahead at 8). At the worst root (`…leo-glacier~…topan-00202#358`) the gap is the continuation's: with
  `ai-puzzles show --play`, Petty Cash then its best second action scores 0.477 against 0.583 for the best line without
  it, and the two full three-click lines (Petty Cash, install the agenda in the existing remote, install the asset in a
  new one; or the two installs and a credit) leave the Runner at 0.840 ±0.018 and 0.818 ±0.019 at its next decision:
  level. Ritual first (20 Runner turn starts, level or worse in 18) is open to the same bias. Spin Doctor's
  remove-from-game ability is not offered at the 20 turn starts found, so that line cannot be posed there. The loop 2
  games these findings came from no longer replay under today's card behaviour (an action becomes illegal within the
  first 115), so their exact positions could not be used. Mercia's free install, a second Jailbreak on an unchanged R&D,
  GAMEDRAGON™ Pro and the NSG Core items (Synapse Global, Touch-ups) wait for positions.
- **The same bias in the certified puzzles and the regret suite.** The 26 teacher-certified puzzles and the suite's
  labels come from the same one-step teacher, so some may be continuation artifacts, most likely where the right action
  needs a good follow-up in the same turn. They are kept with their source recorded; a teacher that plays the root's own
  turn by a search, not the heuristic, is the fix (plan section 9).

**Baseline** (Standard; box set 49 puzzles, 10 held out; NSG Core set 5):

| Category | v30 / v26 | v29 / v25 | v28 / v24 |
|---|---|---|---|
| sequencing | 2/2 | 0/2 | 0/2 |
| agenda exposure | **0/4** | 0/4 | 0/4 |
| punisher risk | 9/9 | 7/9 | 7/9 |
| run targeting | 4/8 | 4/8 | 4/8 |
| economy | 5/8 | 5/8 | 6/8 |
| access and trash | 3/3 | 3/3 | 3/3 |
| rez timing | 6/10 | 6/10 | 6/10 |
| hand management | 5/5 | 5/5 | 4/5 |
| **Box, all** | **34/49** | 30/49 | 30/49 |
| Box, held out | 5/10 | 5/10 | 5/10 |
| NSG Core | 5/5 | 5/5 | 1/5 |

**Gate:** agenda exposure is at 0 of 4 for the defaults, so the suite has room to move. The teacher-certified puzzles
score the same for all three version pairs (the heuristic's choice at those roots did not change between them); they are
what the planner (S5) is expected to move.

**Short of the target.** 54 puzzles against 60, 8 of the 10 categories (no ICE placement or inference puzzle yet: no ICE
install root held the teacher's lead at 128 samples, and inference needs a position where the right choice depends on a
card the bot can only infer), and 10 of 54 held out against a third (the converted tests cannot be held out). The NSG
Core set has only the 5 converted tests; certified puzzles for it need an NSG regret suite.

## Policy versions

### S3: one live policy (5 October 2026)

**Corp v31 and Runner v27** are the live policies: v30's and v26's behaviour with every version check resolved and the
dead branches deleted. Every earlier version is `LegacyCorpPolicy` or `LegacyRunnerPolicy` under
`src/Netrunner.AI/Legacy/`: the policy files of 94a7404, changed only by the class's name, which
`PolicyVersionTests.TheLegacyFilesAreThePoliciesFrozenAtS3` pins by hash. `OfflinePolicies.Create` routes by version;
the profiles give v31 and v27 v30's and v26's settings; the ladder's `standard-prev` entrant is v30 and v26.

| Policy files | Lines | `Generation` references |
|---|---:|---:|
| Before (9 files, every version) | 2,760 | 135 |
| Live after (Corp v31, Runner v27) | 2,583 | 4 (the context's generation, pinned) |
| Legacy (frozen copies) | 2,760 | 135 |

Besides the resolved checks, the Runner's run code lost its first estimate (`Protection`) and its approach-toll
fallback, which the whole-run model replaced in every live game, and its v16 rules for Creative Commission and Docklands
Pass; the Corp lost v24's end-the-run subroutine value. Those versions were never defaults.

**What stays versioned: the shared helpers.** `HeuristicContext`, `RunnerValues` and `RunModel` still switch on the
generation (about 20 checks), because every helper of the heuristic stack takes a `HeuristicContext` and freezing them
would split shared types (`CardTracker`, the run model) across a type boundary. The live policies pass v30's and v26's
generation (25 and 22). A later change to a helper must leave the older generations' behaviour alone, which the frozen
benchmark digests and the identity ladder below check, or move that helper into `Legacy/` first.

**Gate: identical game by game.** `--entrants standard-prev,standard --deals 240 --verify-replays-every 8`: each deal's
four games (v31 or v30 against v27 or v26) must end in the same state.

| Pool | Deals | Games | Deals whose four games are identical | Errors |
|---|---:|---:|---:|---:|
| Core Battle Box | 240 | 960 | 240 | 0 |
| Gateway | 240 | 960 | 240 | 0 |

The seat-swap pairs are identical because an agent's random stream is seeded from the match seed and its side only;
`RatingLadderTests.TheLiveAndThePreviousVersionShareTheirSeeds` asserts it, so a change that seeds from the version
fails there instead of voiding this gate. `make bot-check` passes (AI 136, Match 1,107, CLI 185), the quick M5 cases
unchanged.

### S1.4: every meaningful group (5 October 2026)

`ai-regret extend` gave every root of the box suite its meaningful groups (those whose priority band is within one of
the best group's, a planned candidate read through the planner's offset): 32,821 groups became 57,109 (5.0 to 8.8 a
root), in 2 min 49 s. The new groups have no labels yet; S1.5 labels them all. `ai-regret score --label-missing`
labelled, on demand, every group the S1.3 versions chose that had no value (68 Runner, 88 Corp, each with its root's
settings and seed), so the table below counts every choice:

| Comparison | S1.3 (choices outside the top six dropped) | S1.4 (every choice labelled) |
|---|---|---|
| Runner v24 − v25 | +0.0025 [0.0019, 0.0033] | +0.0030 [0.0023, 0.0038] |
| Runner v24 − v26 | +0.0024 [0.0017, 0.0033] | +0.0029 [0.0021, 0.0039] |
| Runner v25 − v26 | −0.0001 [−0.0002, 0.0002] | −0.0001 [−0.0004, 0.0002] |
| Corp v28 − v29 | +0.0005 [−0.0002, 0.0012] | +0.0005 [−0.0001, 0.0011] |
| Corp v28 − v30 | +0.0013 [0.0004, 0.0024] | +0.0016 [−0.0004, 0.0033] |
| Corp v29 − v30 | +0.0008 [0.0001, 0.0017] | +0.0011 [−0.0005, 0.0028] |
| Runner v26 − v27, Corp v30 − v31 | | 0.0000 [0.0000, 0.0000] |

**Gate:** no version has an unlabelled choice. The bias the S1.3 record named is confirmed: counting the older versions'
choices outside the heuristic's best six raises every difference. Those choices are rare and costly, so the Corp's
intervals also widen past zero; the Runner's separation holds. The live v31 and v27 choose as v30 and v26 at every root
(S3's agreement check).

| Version (Standard) | Regret, all | Held out |
|---|---|---|
| Runner v24 | 0.0410 [0.0393, 0.0430] | 0.0399 |
| Runner v25 | 0.0380 [0.0364, 0.0397] | 0.0354 |
| Runner v26, v27 | 0.0381 [0.0365, 0.0399] | 0.0359 |
| Corp v28 | 0.0313 [0.0285, 0.0344] | 0.0295 |
| Corp v29 | 0.0309 [0.0281, 0.0338] | 0.0291 |
| Corp v30, v31 | 0.0297 [0.0268, 0.0327] | 0.0263 |

### S1.5: the turn-line teacher (6 October 2026)

**What the teacher values now.** At a turn-action root, a candidate is valued at its best line of the root side's turn,
not at the candidate followed by the heuristic's play of the rest of the turn. A line is a rank path: the candidate,
then the heuristic's k-th distinct choice (copies of one card are one choice) at each later turn action of that turn.
Nested choices, the opponent and later turns are played as before. `TurnPlanner.BestLine` runs a beam of 5 over rank
paths, screens every line with a one-turn play-out on a quarter of the samples, then plays the heuristic's own line and
the best other line to the 4-turn horizon on every sample, and keeps the better. Elsewhere (run, rez and priority
choices) a candidate is valued as before. Lines that leave the turn in the same state share one play-out
(`EngineJson.SearchFingerprint`, an in-process fingerprint that also covers simulated states;
`RegretSuiteTests.LinesThatLeaveTheTurnInOneStateHaveOnePlayOut` checks that equal fingerprints give equal play-outs).
The shipped planner has the same search behind `plan-lines`, which no profile sets (Hard and every frozen digest are
unchanged; the twin tests pass with it on).

**Choosing the settings.** The spec's search, a beam of `plan-width` (3) with every line screened by a full play-out on
a quarter of the samples and the better half played on the rest, did not remove the Petty Cash artifact, and cost more
than the spec's estimate. At the worst root (`…leo-glacier~…topan-00202#358`, 128 samples, 4-turn horizon):

| Search | Petty Cash first | Best group |
|---|---:|---:|
| One-step (S1.2) | 0.257 | 0.487 |
| Beam 3, full play-out screen, better half | 0.388 | 0.509 |
| Beam 4, the same | 0.489 | 0.564 |
| Beam 5, the same | 0.615 | 0.657 |
| Beam 8 (every distinct choice at this root) | 0.615 | 0.657 |
| Beam 5, screened by the leaf at the turn's end, two finalists | 0.257 | 0.564 |
| **Beam 5, one-turn screen on a quarter, two finalists** | **0.615** | **0.618** |

The line Petty Cash needs takes the heuristic's 4th and 5th choices at the next two clicks, so a beam of 3 cannot find
it; the heuristic orders a turn's later clicks poorly (S5.0 records what that means for Standard). The leaf at the
turn's end cannot see why the line is good; a one-turn play-out can. Cost on a 120-root sample of the suite (32 samples,
12 workers):

| Labelling | Time | Against one-step |
|---|---:|---:|
| One-step | 212 s | 1.0× |
| Beam 3, full play-out screen, better half | 1,187 s | 5.6× |
| The same with the play-out memo (labels identical) | 981 s | 4.6× |
| Beam 5, one-turn screen on every sample, two finalists | 1,304 s | 6.2× |
| **Beam 5, one-turn screen on a quarter, two finalists** | **582 s** | **2.75×** |

**Relabelling** the whole box suite (6,512 roots, all 57,197 meaningful groups, none unlabellable) took **7 h 9 min** on
12 workers, at a peak of 1.1 GB. A first run was stopped by the machine's memory reaper at about half way, with nothing
saved, while an unrelated build held 7 GB; `ai-regret label` now rewrites its file every 50 games, whole or not at all,
and `--missing` resumes it. The S1.2 labels are kept as `labels-v1.jsonl.gz` (and `labels-v1-repeat*`); the line
labels are the suite's `labels.jsonl.gz`.

**The Petty Cash check** (the 24 roots of S2's finding, 128 samples, 4-turn horizon): Petty Cash first is within noise
of the best group (the gap at most the two standard errors' sum) at **18 of 24** roots, against 13 for the one-step
teacher; the mean gap falls from 0.026 to 0.010 and the largest from 0.230 to 0.060. The worst root's gap is 0.003.
Of the 6 roots still behind (by 0.014 to 0.060), 5 keep Petty Cash's heuristic line as its best and their gap is the
one-step gap: there Petty Cash is likely worse, not undervalued.

**Recertification** of the 26 teacher-certified puzzles at 128 samples with the line teacher (the same rule: the best
group passes, its standard error at most 0.04, every failing group 0.15 or more behind): **24 hold**. Two move to a
`teacher-v1` split, which `ai-puzzles run` leaves out of the gate (`--split teacher-v1` runs them):
`teacher-7a456081`, whose rejected install now reaches the best line too (0.656, lead 0.000), a continuation artifact
of the one-step teacher; and `teacher-00152981`, whose rejected run's best line closes the lead to 0.142. The
defaults failed both, so they pass 34 of the gate's 47 box puzzles (34 of 49 before).

**Drift** (the 32,977 groups both teachers label; the line teacher never values a group below the one-step teacher on
the same samples, and 21,240 are unchanged):

- The other line won at **35.6%** of those groups (40.4% at turn roots; 37.6% of all 57,197).
- Mean gain **+0.0167** a group; past twice its standard error (unpaired, so conservative) at 4.0% of groups, by
  +0.140 on average, which is **+0.0055** a group.
- The best group changed at **22.6%** of roots, below the noise floor (next), so it says nothing on its own. The best
  value rose by **+0.0108** on average, and by **+0.0023** counted only where the rise passes twice its standard
  error.

**The labels carry a lift.** Each group's value is the better of two play-outs on the same samples, which sits above
the better line's true value by about half a standard error where the two are close, as these roots were drawn to be.
Most of the mean rise above is that lift. Every group gets the same treatment, so paired regret between versions stays
fair, but values are not comparable with `labels-v1`'s.

**Noise floor** with the line teacher (the 145 roots of the S1.2 repeat, repeat seed 2): the two labellings pick
different best groups at **57%** of roots (one-step on the same roots: 50%), median standard error 0.032; a flip costs
0.024 on average (median 0.005, 90th percentile 0.068) against a mean spread of 0.121. The line labels have 8.8 groups
a root against the one-step labels' 6 there, so more flips are expected.

**Gate: S1.3's separation on the new labels.** Every choice of every version is labelled (no on-demand labels needed),
which is S1.4's gate.

| Comparison | S1.4 (one-step, every choice) | S1.5 (line teacher) |
|---|---|---|
| Runner v24 − v25 | +0.0030 [0.0023, 0.0038] | +0.0030 [0.0022, 0.0038] |
| Runner v24 − v26 | +0.0029 [0.0021, 0.0039] | +0.0030 [0.0022, 0.0038] |
| Runner v25 − v26 | −0.0001 [−0.0004, 0.0002] | 0.0000 [−0.0004, 0.0004] |
| Corp v28 − v29 | +0.0005 [−0.0001, 0.0011] | +0.0005 [−0.0001, 0.0011] |
| Corp v28 − v30 | +0.0016 [−0.0004, 0.0033] | +0.0008 [−0.0007, 0.0025] |
| Corp v29 − v30 | +0.0011 [−0.0005, 0.0028] | +0.0003 [−0.0009, 0.0017] |
| Runner v26 − v27, Corp v30 − v31 | 0.0000 [0.0000, 0.0000] | 0.0000 [0.0000, 0.0000] |

The Runner passes: v24 separates from v25 and v26 as before. **The Corp does not**: no Corp pair separates, as at S1.4
(where counting every choice already widened the Corp's intervals past zero), and the line teacher narrows the
differences further. The Corp's versions differ in few turn-action choices (v28 and v29 regret the same 0.0406 at turn
roots, v30 0.0402), and the line teacher rates more of a turn's orderings alike, which is what it is for. Separating
the Corp's versions needs more Corp roots where they choose differently; no step of the plan adds them yet, so this
gate is open for the Corp.

| Version (Standard) | Regret, all | Turn | Run | Held out | Agreement |
|---|---|---|---|---|---|
| Runner v24 | 0.0477 [0.0458, 0.0496] | 0.0559 | 0.0110 | 0.0495 | 0.220 |
| Runner v25 | 0.0447 [0.0427, 0.0463] | 0.0524 | 0.0108 | 0.0447 | 0.228 |
| Runner v26, v27 | 0.0447 [0.0428, 0.0464] | 0.0523 | 0.0108 | 0.0448 | 0.227 |
| Corp v28 | 0.0331 [0.0304, 0.0362] | 0.0406 | 0.0204 | 0.0338 | 0.293 |
| Corp v29 | 0.0327 [0.0300, 0.0355] | 0.0406 | 0.0192 | 0.0334 | 0.298 |
| Corp v30, v31 | 0.0324 [0.0297, 0.0354] | 0.0402 | 0.0192 | 0.0307 | 0.290 |

Turn-root regret rises for every version (Runner v26 0.0442 → 0.0523, Corp v30 0.0360 → 0.0402): the line teacher finds
better turns than the heuristic plays, and the lift adds to it. Run-root values are unchanged.

**Known limits, for S5 and S6.** Only one line besides the heuristic's is played to the horizon; if the one-turn screen
misranks, the best line is missed, and a blunder-list root that turns out to be a missed line is the sign to revisit
it. Without the teacher's play-out, `plan-lines` takes the best of every screened line, which is more optimistic than
the teacher and favours candidates whose turn has more later clicks (S5.1's gates check it).

**The Corp's separation: why it fails (6 October 2026).** Regret below is on the line teacher's labels unless named.
`ai-regret score --discordant A,B` lists the roots where two versions chose different groups:

| Pair (Standard, all roots) | Discordant roots | Over the discordant roots | Over every root |
|---|---|---|---|
| Corp v29 − v30 | 272 (all turn roots) | +0.0029 [−0.0087, 0.0149] | +0.0003 [−0.0009, 0.0017] |
| Corp v28 − v30 | 324 (272 turn, 52 run) | +0.0060 [−0.0070, 0.0198] | +0.0008 [−0.0007, 0.0025] |
| Corp v29 − v30, `labels-v1` | 272 | +0.0108 [−0.0017, 0.0245] | +0.0011 [−0.0005, 0.0028] |

272 discordant roots are enough to read, so this is not dilution: v30 is level where it chooses differently, and the
one-step teacher did not separate the pair either. v30's change from v29 was four rules (Petty Cash first, IP
Enforcement, Mercia's free install, an agenda held in HQ); the ladder's +50 Elo was for the four together, never
attributed. Split by agenda installs (value of v30's choice − v29's, two groups relabelled at 128 samples):

| Discordant roots | Roots | 4 turns | 8 turns |
|---|---:|---|---|
| v29 installs an agenda in a remote, v30 holds it | 119 | −0.0021 [−0.0280, 0.0285] | −0.0005 [−0.0279, 0.0299] |
| No agenda install | 144 | +0.0056 [+0.0001, 0.0116] | +0.0059 [−0.0003, 0.0127] |
| Both install an agenda | 8 | −0.0089 | +0.0032 |

v30 is ahead where no agenda is involved and level on the agenda hold. The agenda roots' interval is wide (it cannot
exclude +0.02 a decision, about what a 50 Elo gain spread over a few decisions a game would be), so "level" is a weak
reading. **The horizon is closed as a suspect:** at 8 turns neither mean moves.

**The rollout's Runner is the blind spot.** `ai-regret exposure` follows every agenda the Corp installs in a remote
until it is scored, stolen or trashed, and asks the run model, at the Runner's next turn, whether the Runner can get in
(unrezzed ICE is counted, not priced). Over the suite's games (3,779 agendas):

| Agendas in a remote | Count | Run at least once | Stolen | Scored |
|---|---:|---:|---:|---:|
| The Runner can get in, every ICE known | 299 | 43% | 36% | 60% |
| The Runner can get in, 1 unrezzed ICE | 1,337 | 29% | 17% | 78% |
| The Runner can get in, 2 or more unrezzed | 1,136 | 44% | 16% | 76% |
| The Runner cannot get in | 485 | 9% | 5% | 87% |
| Scored before the Runner's turn | 522 | 0% | 0% | 99% |

Where every ICE is known and the run model says the Runner gets in, it runs fewer than half of those remotes, and
steals 107 of the 129 it runs. In the teacher's own play-outs of v29's install at the 119 agenda roots (128 samples, 4
turns; 15,232 play-outs), the Runner runs the agenda's remote in **19%** of them, steals it in 14%, and the Corp scores
it in 62%; when it runs, it steals 75%. Neither instrument's Runner punishes an exposed agenda: the ladder's is the live
Standard (v26 and v27 here), and the teacher's rollouts model the Runner as v7, the planner's opponent model
(`RunnerHeuristicPolicy.LatestHeuristic`, kept so the shipped Corp planner plays as it did; the Hard teacher sets no
`plan-model`, and at Runner roots it models the Corp as v8 in the same way). So the agenda-hold rule is neutral in
self-play: neither Runner punishes what it guards against (an outside player did, which is why v30 has the rule).

**What closes the Corp gate.** Not a relabel at a longer horizon: a Runner that values a remote the Corp has just
installed into and that it can get in to (Runner v28, a live-policy change gated as any other), and a teacher whose
rollouts model the opponent by the live Standard version (`plan-model 1`), after which the suite is relabelled and the
agenda roots are read again. S1.3's gate stays open for
the Corp until then. S1.6, the targeted-roots sampler, is still worth building for S4.2 and S5.3, but it does not fix
this.

### Runner v28: a face-down remote card is the agenda it may be (6 October 2026)

**Why.** The S1.5 follow-up found that the bot Runners, the live one on the ladder and v7 in the teacher's rollouts,
rarely punish an agenda in a remote, so neither instrument could see the Corp's exposure (an outside player could). The
base rate, from the Core Battle Box suite's games (every card the Corp installed in a remote, unadvanced and face down
at the Runner's next turn; `ai-regret exposure --all-roots`):

| The remote's ICE | Cards | Agenda | Asset | Ambush | Upgrade | Runner v27 runs it at its next turn |
|---|---:|---:|---:|---:|---:|---:|
| None | 1,630 | 0% | 68% | 25% | 7% | 38% |
| 1 | 741 | 71% | 15% | 2% | 13% | 10% |
| 2 | 773 | 78% | 4% | 0% | 19% | 12% |
| 3 or more | 298 | 59% | 0% | 0% | 41% | 11% |

The agenda column counts Tomorrow's Headline, an agenda that is also an ambush (3% behind one or two ICE). The Corp
protects agendas and leaves assets and ambushes naked; the Runner did the opposite. Asked at those decisions (`--version
runner-heuristic-v27`), it scored a run on a protected agenda remote it could get into (every ICE known) at a median of
−720 against 190 for a naked asset: every face-down card was worth a flat 190, which never pays for the ICE. (The
exposure count asks the run model at the Runner's next turn only, not "that turn or the next", so the 43% the S1.5
record quotes is the share of remotes run at all while the card stayed, from the next turn on.)

**The change** (`RunnerValues.ServerV2` at generation 23, `RunnerInference.RootAgenda`). An unadvanced face-down card in
a remote is worth 190 plus the chance it is an agenda times an agenda's value over that (500 and 180 a point, as a known
one), weighted by the profile's inference scale. The chance is the tracker's belief of the slot where it has one, and
otherwise the agenda share of the unseen root cards (the Corp's list for Hard, the pool for Standard) with the odds
tripled behind ICE and cut to a tenth in a naked remote (the table's 71% against a pool share of about 44%). An advanced
card, trap risk and every self-flatline check are as before. v27 stays constructible beside it (generation 22) so the
regret suite can compare them; the legacy policies and frozen digests are unchanged.

**Gates** (labels: the line teacher's, `labels.jsonl.gz`):

- **Regret:** `--discordant runner-heuristic-v27,runner-heuristic-v28`: 398 discordant Runner roots, all turn roots (at
  314 v28 runs where v27 took a credit, an ability, an install, a draw or a card, and at 82 both run, on different
  servers), v27 − v28 **+0.0179 [0.0113, 0.0245]**; over all 3,960 Runner roots +0.0018 [0.0012, 0.0024]; both
  separated. Regret all 0.0447 → 0.0429, held out 0.0448 → 0.0434. No choice needed an on-demand label.
- **Puzzles:** level (box 34 of 47, NSG Core 5 of 5, both versions). The three run-targeting failures are R&D runs,
  which this change does not touch.
- **Ladders** against `standard-prev` (Corp v30, Runner v26 ≡ v27): Core Battle Box, 400 deals, Runner **+44 Elo [11,
  81], separated** (score rate 0.28 → 0.34); Gateway, 240 deals, +11 [−26, 49], level. The Corp sides are identical.
- **Self-flatlines** (`ai-runner-diagnosis`, the box ladder's 1,600 games): 8% against 7%, 0.6 standard errors apart.
  Nearly all are Measured Response (54 against 48 in 800 games each), which needs a successful run the turn before, so
  more runs bring more of them; v26's Measured Response guards hold. Wins 28% → 34%, agenda losses 43% → 36%.
- **Lints** (`ai-lint`, the same games): the Runner lints are zero for both versions and the Corp's rates equal.
- **Exposure in the new games:** v28 runs a protected remote at its next turn 53% of the time against v27's 10%, steals
  28% of the agendas there against 10%, and the Corp scores 62% of them against 80%. Naked remotes: 45% against 38%.
- **Per-slice fuzz** (`scripts/fuzz.sh <pool> --games-per-pairing 8 --verify-replays-every 8`): every pool ok, every
  game finished: official 24 games, Gateway 288, Elevation 1,152, Gateway + Elevation 288, NSG Core 2,592; 543 replays
  verified.

### Teacher v2: the suite relabelled with the live opponent (6 October 2026)

**The teacher.** The S1.5 line search (beam 5, a one-turn screen on a quarter of the samples, two finalists, a 4-turn
horizon, set 4 at the leaf, 32 samples), with the rollouts modelling the opponent by the live Standard heuristic
(`hard-model`, `plan-model 1`): Runner v28 at Corp roots and Corp v31 at Runner roots, where the S1.5 labels
(`labels-v1-lines`, teacher v1-lines) modelled the pinned Runner v7 and Corp v8. Relabelling the box suite (6,512 roots,
57,197 groups, none unlabellable) took **7 h 48 min** on 12 workers. The labels are the suite's `labels.jsonl.gz`;
regret below is on them unless named.

**Noise floor** (the 145 roots of the S1.2 repeat, repeat seed 2): **61%** best-group disagreement (v1-lines 57%),
median standard error 0.032.

**Drift from v1-lines** (every group both label; both teachers take the better of two lines, so the lift that carries is
the same in both and the drift is the opponent's):

| Roots | Mean value change | Past 2 SE up / down | Best group changed |
|---|---:|---|---:|
| Corp turn (1,604) | −0.126 | 1.3% / 60.4% | 71% |
| Corp run (944) | −0.122 | 1.0% / 56.4% | 37% |
| Runner turn (3,229) | −0.023 | 3.5% / 10.8% | 69% |
| Runner run (726) | −0.029 | 4.4% / 13.7% | 30% |

The best group changed at 60.6% of roots, at the noise floor. The Corp's values fell by an eighth of a game: the live
Runner punishes what v7 did not. The Runner's fell a little: Corp v31 is a stronger opponent than v8.

**Recertification** of the 26 teacher-certified puzzles at 128 samples with teacher v2 (the same rule): **14 hold**. Ten
more fail and move to a `teacher-v2` split, out of the gate (`ai-puzzles run --split teacher-v2`): three because the
accepted action is no longer the best (`teacher-44d22315` and `teacher-4da9c5de`, rez choices; `teacher-93609fc4`, an
install), one because its best group's standard error is over 0.04 (`teacher-d907ce15`), and six because the lead falls
under 0.15 as values shrink against the live opponents (`teacher-2920124f`, `-b39f5b92`, `-20e668e7`, `-8b1c9af3`,
`-9570ba07`, `-dc91ae5e`). The two `teacher-v1` puzzles fail again. The gated box set is now 37 puzzles.

**S1.3's table on teacher v2** (labels: `labels.jsonl.gz`, teacher v2; every choice labelled, none on demand):

| Comparison | Every root | The discordant roots |
|---|---|---|
| Runner v24 − v25 | +0.0027 [0.0020, 0.0035] | |
| Runner v24 − v26 | +0.0028 [0.0020, 0.0037] | |
| Runner v25 − v26 | +0.0001 [−0.0003, 0.0004] | |
| Runner v27 − v28 | +0.0014 [0.0008, 0.0020] | |
| Corp v28 − v29 | +0.0007 [−0.0001, 0.0014] | |
| Corp v28 − v30 | **+0.0022 [0.0005, 0.0040]** | **+0.0173 [0.0049, 0.0298]** (324 roots) |
| Corp v29 − v30 | +0.0015 [−0.0001, 0.0033] | **+0.0142 [0.0010, 0.0284]** (272 roots) |
| Runner v26 − v27, Corp v30 − v31 | 0.0000 | |

| Version (Standard) | Regret, all | Turn | Run | Held out |
|---|---|---|---|---|
| Runner v24 | 0.0429 [0.0413, 0.0447] | 0.0505 | 0.0094 | 0.0425 |
| Runner v25 | 0.0402 [0.0386, 0.0419] | 0.0472 | 0.0092 | 0.0387 |
| Runner v26, v27 | 0.0401 [0.0385, 0.0420] | 0.0471 | 0.0092 | 0.0384 |
| Runner v28 | 0.0387 [0.0374, 0.0406] | 0.0454 | 0.0092 | 0.0369 |
| Corp v28 | 0.0449 [0.0419, 0.0476] | 0.0579 | 0.0228 | 0.0476 |
| Corp v29 | 0.0442 [0.0412, 0.0470] | 0.0579 | 0.0210 | 0.0469 |
| Corp v30, v31 | 0.0427 [0.0395, 0.0460] | 0.0555 | 0.0210 | 0.0452 |

**The Runner:** the ordering is unchanged (v24 separates from v25 and v26 by the same margins as on v1-lines), and v28
is ahead of v27 on the new teacher too. The opponent model did not reorder the Runner.

**The Corp:** for the first time the suite agrees with the ladder. v30 separates from v28 over every root and over the
discordant roots, and from v29 over the 272 roots where they choose differently (over every root it falls just short).
Split by agenda installs (value of v30's choice − v29's, the 32-sample labels):

| Discordant roots | Roots | v1-lines | Teacher v2 |
|---|---:|---|---|
| v29 installs an agenda in a remote, v30 holds it | 119 | +0.0007 [−0.0239, 0.0289] | +0.0185 [−0.0099, 0.0463] (v30 better at 58, v29 at 49) |
| No agenda install | 144 | +0.0064 [+0.0001, 0.0129] | +0.0150 [+0.0061, 0.0245] |

The agenda roots move the right way and stay inside zero at 119 roots, as the probe said: the sample is too small, not
the teacher wrong. That is S1.6's reason: targeted roots where Corp v29 and v30 choose differently. S1.3's gate for the
Corp is closed by teacher v2 over the discordant roots; the agenda-hold rule's own reading waits for S1.6.

### S1.7: labelling cost (7 October 2026)

**The teacher's version.** Every label names its teacher (`teacherVersion`): **v1** (S1.2, one-step, `labels-v1`),
**v1-lines** (S1.5, the line search with the pinned Runner v7 and Corp v8, `labels-v1-lines`), **v2** (the line search
with the live opponent, `labels.jsonl.gz`); `ai-regret tag` wrote them into the committed files. The teacher plays the
live Hard bot of each side and models the other by the live Standard, so a label is named v2 only while those are Corp
v31 and Runner v28: after a policy bump a new label's name carries the versions instead, and the tagged files keep their
names. `score` prints the labels and teacher beside every table and comparison (`teacher v2 (6512 roots)`), and refuses
a root whose values come from two teachers (a group labelled on demand into a label names the teacher it came from).

**The core** (`ai-regret core --roots 2000 --seed 1`, a marking, not a run): **2,050 roots** in 302 games, 466 held out
(22.7%, the suite's share 22.2%), drawn by deal. `score --core` reads it. **Gate:** the core reads as the whole suite
does within the intervals (teacher v2):

| Comparison | Core | Whole suite |
|---|---|---|
| Runner v24 − v25 | +0.0033 [0.0021, 0.0045] | +0.0027 [0.0020, 0.0035] |
| Runner v24 − v26 | +0.0038 [0.0025, 0.0049] | +0.0028 [0.0020, 0.0037] |
| Runner v27 − v28 | +0.0011 [0.0003, 0.0021] | +0.0014 [0.0008, 0.0020] |
| Corp v28 − v30, every root | +0.0022 [−0.0007, 0.0049] | +0.0022 [0.0005, 0.0040] |
| Corp v28 − v30, discordant | +0.0193 [−0.0041, 0.0434] (95) | +0.0173 [0.0049, 0.0298] (324) |
| Corp v29 − v30, discordant | +0.0188 [−0.0073, 0.0428] (78) | +0.0142 [0.0010, 0.0284] (272) |

Every estimate falls within the other's interval. The Corp's separations need the whole suite's roots (the core has a
third of them), as the plan expects: comparisons use every root both versions are labelled at.

**Adaptive samples** (`ai-regret label --decide 8 --record 8 --extend-to 32`; the deciding samples are discarded, and a
lines root reruns the v2 search on all its recording samples at each step, its memos making the samples already played
free). Against their flat 32-sample v2 labels, on 200 core roots:

- values: mean signed difference **−0.0000** (standard error 0.0008) over 1,695 groups, no lift either way; mean
  absolute difference 0.0216;
- the best group differs at 40.5% of roots, under the noise floor (61%);
- Runner v24 − v28 on the 115 Runner roots: +0.0027 [−0.0001, 0.0063] adaptive, +0.0032 [0.0001, 0.0067] flat;
- **cost: 1,480 s against about 860 s flat.** 181 of the 200 roots extended to 32 recording samples: the suite's roots
  were drawn where the heuristic's top two are close, and with 8.8 groups a root's best two are almost never two
  standard errors apart after 8 samples, so nearly every root pays the 8 deciding samples and the reruns on top of 32.

The adaptive labels are sound but save nothing on the suite's roots, so the core is relabelled flat at 32. Adaptive
samples are kept for S1.6's targeted roots, where the two versions' choices usually differ clearly, and their saving
there is measured on S1.6's first run rather than assumed. One point of the design to watch there: an undecided root
stops extending once its recording samples separate, which is optional stopping on the recorded samples; the signed
difference above shows no lift from it on these roots.

**Pruning's miss rate, per labelling** (the share of roots where a flat 32-sample labelling's best group was pruned):

| Labelling | Roots compared | Prune | Missed |
|---|---:|---:|---:|
| S1.6, Corp v29/v30 and v28/v29 targeted roots (turn sample) | 200 | best 3 | 17% (34) |
| S4.2, the planner pairs' targeted roots (sample, seed 2) | 100 | best 4 | 10% (10) |

S4.2 kept four finalists: the miss rate fell to 10% and the samples rose from 48% of flat's to 62% (1,159 roots in
65 min, 3.4 s a root, against flat's 4.6 s on its sample).

### S1.6: targeted roots (7 October 2026)

**The roots.** `ai-regret diverge` replayed the suite's 974 games and asked two Corp versions (Standard) at every
turn-action and run-choice decision; the positions where they chose different groups became roots, both choices
recorded (`diverge:VERSION=GROUP` in the root's categories), deduplicated by position and held out by deal:

| Pair | Roots (before deduplication) | Kind | Held out | Groups a root | Time |
|---|---:|---|---:|---:|---:|
| Corp v29, v30 | 2,073 (4,514) | turn | 528 | 13.8 | 599 s |
| Corp v28, v29 | 499 (1,096) | run | 66 | 3.3 | 573 s |

179 of the 2,572 were already suite roots (they keep their labels and gain the choices); the other **2,393** were
labelled by teacher v2 and merged (`ai-regret merge`): the suite is now 8,905 roots, 4,945 of them the Corp's.

**Pruning, measured** (`--decide 8 --record 24 --prune 3`: every group 8 deciding samples, then 24 recording samples for
the best three and both chosen groups; a pruned group keeps its deciding value, marked, never a root's best). The 2,393
roots took **2 h 59 min** (10,744 s). Against flat 32-sample labels of 200 targeted turn roots (2,438 s, 12.2 s a root):

- **samples: 48% of flat's** (13.6 groups a root, 4.2 recorded);
- recorded groups: mean signed difference −0.0046 (standard error 0.0015), mean absolute 0.0237. The sign is the
  selection, not a lift: the recorded groups were chosen for their deciding samples, which flat's value includes and the
  pruned value does not;
- the best group differs at 36%, under the noise floor; **flat's best was pruned at 17% of roots**, so a pruned root's
  best is often too low and its absolute regret reads lower (Corp v29 0.0791 against 0.0892);
- the pair's regret difference agrees within the intervals: Corp v29 − v30 −0.0016 [−0.0224, 0.0217] pruned, +0.0038
  [−0.0174, 0.0265] flat;
- noise floor on 200 targeted roots (repeat seed 2): 56% best-group disagreement, median standard error 0.045
  (`labels-targeted-repeat*`, `labels-v2-targeted-repeat*` since S1.8).

**Verdict: pruning pays on targeted roots** (about half the samples, the comparison unchanged) and is kept for them. It
biases a root's absolute regret low, so absolute regret is never quoted from targeted roots: it is quoted on the core,
which relabels flat (S1.7). `bot-check`'s regret line now reads the core's held-out roots.

**Gate: the Corp separates** (teacher v2, every choice labelled, none of a pruned group):

| Comparison | Discordant roots | Over the discordant roots | Every Corp root (4,945) | Before (S1.5's table) |
|---|---:|---|---|---|
| Corp v29 − v30 | 2,198 | **+0.0180 [0.0120, 0.0243]** | +0.0080 [0.0052, 0.0103] | +0.0142 [0.0010, 0.0284] (272) |
| Corp v28 − v30 | 2,717 | **+0.0231 [0.0176, 0.0287]** | +0.0127 [0.0092, 0.0156] | +0.0173 [0.0049, 0.0298] (324) |
| Corp v28 − v29 | 519 | **+0.0451 [0.0332, 0.0593]** | +0.0047 [0.0033, 0.0061] | +0.0007 [−0.0001, 0.0014] (all) |

The every-root column mixes the targeted roots in, so it is a comparison, not an absolute regret. **The agenda-hold
rule**, read where v29 and v30 choose differently:

| Discordant roots (v29 − v30) | Roots (targeted) | Regret difference | v30 better / v29 better |
|---|---:|---|---|
| v29 installs an agenda in a remote, v30 holds it | 1,201 (1,146) | **+0.0241 [0.0141, 0.0340]** | 609 / 505 |
| No agenda install | 945 (881) | +0.0112 [0.0063, 0.0167] | 537 / 328 |
| Both install an agenda | 39 | −0.0126 [−0.0683, 0.0398] | 16 / 21 |
| v30 installs one, v29 does not | 13 | +0.0356 [−0.0286, 0.0990] | 9 / 3 |

At ten times the roots the agenda roots separate: holding the agenda is worth 0.024 a decision against the live Runner
v28, the gain the outside player found and self-play could not see. **S1.3's gate for the Corp is closed** (teacher v2,
Runner v28, and S1.6's roots). The Runner's comparisons are unchanged (v24 − v25 +0.0027 [0.0020, 0.0035], v24 − v26
+0.0028 [0.0020, 0.0037], v26 − v28 +0.0014 [0.0008, 0.0020]).

### S4.1: evaluation feature set 5 (7 October 2026)

`EvaluationFeatures.NamesFor(5)` is set 4's 28 features and 12 more, each from the observing side's view: what its
observation shows, and what its knowledge infers (`Extract(features, catalog, 5, knowledge)`; without knowledge, the
pool prior and no tracker). The Corp reads its own cards; the Runner reads the run model and `RunnerInference`, the
tracker and prior Runner v28 values remotes with.

| Feature | Corp's view | Runner's view |
|---|---|---|
| `exposed-agenda-points` | its agenda points in remotes the Runner can get into now | the same, inferred (`RootAgenda`: the tracker, else the root share moved by protection) |
| `hq-agenda-density` | agendas in its hand over its size | `HqAgendaShare` (tracker) |
| `rd-agenda-density` | agenda points per unseen Corp card (the pool less what it sees) | the same from its prior (the list for Hard) |
| `advancements-left`, `scoring-server-open` | its most advanced agenda's counters still needed, and whether the Runner can get into that server | the most advanced face-down card, its requirement the prior's average |
| `punisher-exposure`, `grip-margin` | a punisher it holds and can pay for against the grip; the grip less the largest damage (punisher or known trap), ±5 | `Punishers`' chance when the grip is short |
| `central-min-cost`, `central-affordable` | the cheaper of HQ and R&D as set 1 prices them, and whether either is open at the Runner's credits | same |
| `money-after-reserve`, `income-cards` | credits less its cheapest unrezzed ICE's rez cost; its rezzed money-making cards | credits less the cheapest central; its money-making rig cards |
| `race-to-move` | the agenda lead in sevenths when it moves next | same |

The score race's own terms (points, near-win, turn, who moves) are set 1's, so only the interaction is new. Archives was
dropped from the central tax: almost never protected, it pinned the term at zero. Each server's run is planned once per
extraction, since set 5 is read at the end of every rollout once S4.2 fits it. `RunnerInference.PunisherDamage` is
`Punishers`' predicate extracted for the Corp's view, the Runner's use unchanged.

**Gate.** A unit test per term on constructed observations, and a twin test (two states differing only in which hidden
card is where give the same features, from either side) in `EvaluationFeaturesTests`; on real box positions
(`RegretSuiteTests.SetFiveReadsRealPositions`, both sides with the teacher's knowledge) every value is finite and every
new term varies except `punisher-exposure`, which is rare in self-play (a castable punisher, the threat met and a grip
under its damage at once, which v26 guards against). No fit yet: S4.2 fits set 5 on the core.

**The leaf's cost** (`ai-regret leaf-cost`, one thread, 8 box games, both sides at every decision, 10,026 positions):
set 5's extraction is **93.1 µs** against set 4's **46.6 µs** (set 5 computes set 4 and then its own terms); with the
observation's build and read (228.0 µs) a leaf is **321.1 µs** against 274.6 µs, 17% more. S0.1 measured the whole leaf
at 217 µs a rollout in the planner, 6.1% of a plan's time; at that share, set 5 adds about 1% to a planner decision.
S5.0's budget reads these numbers.

### S4.2: fitting the leaf to the teacher (7 October 2026)

**The fits** (`ai-fit-evaluation --target teacher --suite data/ai/regret/gateway-elevation --outcome-weight 0.2`; the
core's training roots, teacher v2's root value as a soft target at weight 1 and the game's outcome at weight 0.2,
`LogisticSideModel` on standardised features; report `data/ai/evaluation-v5.report.json`). Held out: the core's
held-out roots, Corp 195 and Runner 268 (622 and 962 trained on):

| Seat | Arm | Teacher log loss | Teacher mean absolute error | Outcome log loss |
|---|---|---:|---:|---:|
| Corp | the training rows' mean teacher value (a constant) | 0.6067 | 0.2254 | 0.7124 |
| Corp | set 4, shipped weights | 0.4930 | 0.1392 | 0.5844 |
| Corp | set 4, fitted to the teacher (`evaluation-v4-teacher.json`) | 0.4847 | 0.1338 | 0.5259 |
| Corp | set 5, fitted to the teacher (`evaluation-v5.json`) | **0.4658** | **0.1149** | 0.5142 |
| Runner | the training rows' mean teacher value | 0.6777 | 0.2068 | 0.6747 |
| Runner | set 4, shipped weights | 0.6386 | 0.1622 | 0.6296 |
| Runner | set 4, fitted to the teacher | 0.5922 | 0.1153 | 0.5538 |
| Runner | set 5, fitted to the teacher | **0.5814** | **0.1068** | 0.5426 |

Set 5 against each set 4 arm, paired root by root (95% bootstrap, 2,000 draws):

| Seat | Against | Teacher log loss | Mean absolute error |
|---|---|---|---|
| Corp | set 4 shipped | −0.0272 [−0.0391, −0.0154] | −0.0242 [−0.0352, −0.0126] |
| Corp | set 4 refitted | −0.0188 [−0.0270, −0.0106] | −0.0189 [−0.0271, −0.0100] |
| Runner | set 4 shipped | −0.0573 [−0.0750, −0.0391] | −0.0554 [−0.0724, −0.0384] |
| Runner | set 4 refitted | −0.0108 [−0.0163, −0.0064] | −0.0085 [−0.0129, −0.0043] |

**The fit gate passes**: set 5 beats both set 4 arms in both seats. The gain is attributed differently by seat: the
Corp's is mostly the features (refitting set 4 recovers about a third of it), the Runner's mostly the refit (about
four fifths). `punisher-exposure` is rare in the core, not absent: non-zero at about 2% of the Corp's rows (mean 0.019)
and as small a share of the Runner's (mean 0.015), and its standardised weights are near zero (Corp 0.007, Runner
0.023). That is expected, since v26 guards against the state it measures (a castable punisher, the threat met and a
grip under its damage), and is not a verdict on the term: self-play rarely shows it, and its unit test covers it.

**The planner arms** (ladder entrants, Hard's settings): `hard` (Corp's set 4, Runner's set 3 with the shipped
weights; set 3 and set 4 read the same from the Runner's side), `hard-set4-teacher` (`plan-evaluation 6`: set 4's
features with the refitted weights) and `hard-set5` (`plan-evaluation 5`). The planner's leaf reads set 5 with its own
knowledge (the tracker, the opponent's list for Hard).

**The roots.** `ai-regret diverge --side S --games 48` (every 20th of the suite's games) for set 5 against each set 4
arm, in each seat; Hard's choices repeat exactly, so a scored root's two choices are the ones `diverge` found:

| Seat | Pair | Discordant roots | Held out | Time |
|---|---|---:|---:|---:|
| Corp | hard-set5, hard | 502 | 121 | 38 s |
| Corp | hard-set5, hard-set4-teacher | 279 | 66 | 39 s |
| Runner | hard-set5, hard | 485 | 119 | 61 s |
| Runner | hard-set5, hard-set4-teacher | 269 | 74 | 60 s |

All turn-action roots (Hard plans run choices with the heuristic). Merged, they are 1,159 roots (the two pairs share
173 Corp and 203 Runner positions), labelled by teacher v2 with four finalists (`--decide 8 --record 24 --prune 4`,
S1.7's miss-rate table): 65 min.

**Gate: the planner on set 5 does not separate from either set 4 arm** (regret difference set 5 minus the other, teacher
v2, labels of the S4.2 roots; negative is set 5 better; no choice unlabelled or of a pruned group):

| Seat | Against | Over the discordant roots | Core held-out, discordant | Core held-out regret (set 5 / other) |
|---|---|---|---|---|
| Corp | set 4 shipped | +0.0059 [−0.0021, 0.0134] (502) | −0.0087 [−0.0242, 0.0055] (53) | 0.0347 / 0.0371 |
| Corp | set 4 refitted | −0.0040 [−0.0117, 0.0039] (279) | −0.0059 [−0.0318, 0.0218] (41) | 0.0347 / 0.0360 |
| Runner | set 4 shipped | −0.0025 [−0.0071, 0.0021] (485) | +0.0078 [−0.0050, 0.0208] (50) | 0.0368 / 0.0354 |
| Runner | set 4 refitted | −0.0029 [−0.0091, 0.0032] (269) | +0.0079 [−0.0080, 0.0263] (32) | 0.0368 / 0.0359 |

(The core columns are the main suite's labels, teacher v2, 466 held-out core roots; Hard Corp's 0.0371 equals the v31
heuristic's by chance: they choose differently at 20 of the 196 roots, and their difference there is −0.0002.)

Every interval spans zero and the signs disagree between the targeted roots and the core. The leaf fits the teacher's
values better by a clear margin, but the planner at Hard's settings does not choose better with it. On the Corp's
targeted roots set 5 is worse where it draws and the shipped leaf advances (42 roots, +0.046) and where it installs and
the shipped leaf takes a credit (20 roots, +0.043).

**The ladder agrees** (box, `hard,hard-set5`, 400 deals, 1,600 games, `--stop-when-clear`, 20 min): level in both
seats, Corp set 5 − set 4 −10 Elo [−42, 18], Runner +14 [−19, 42], not separated.

**Reading.** Not met on the root-value fit: the measurement has two confounds, so it is not a verdict on set 5's
features, and S4.1 is not revisited. The planner's value adds the rollout's log-odds to the heuristic's score, so the
leaf moves only part of a choice; and the leaf was fitted at roots, while the planner reads it where the turn ends.
S4.2b removes both (`docs/history/BOT_PLAN_STEPS.md`).

### S4.2b: the planner's value in win probability (7 October 2026)

**`plan-value 1`** (S5.1's scoring, brought forward): a planned candidate's value is the mean over the samples of its
leaf as a win probability less the sample's root (the leaf at the position before it); the heuristic's score is not
part of it, and among the top band's candidates within `plan-tie` (0.005) of the best value the heuristic's first is
chosen. Entrants `hard-value` (Hard, set 4 shipped) and `hard-set5-value` (Hard, set 5 fitted to the teacher).

**The roots.** `diverge --games 48` (the same games as S4.2's) found 696 Corp and 692 Runner discordant roots, all turn
actions: more than either set 4 pair did under the old value. 741 of them were S4.2 roots whose labels (same teacher,
settings and seed) already recorded both choices and were kept; the other 647 were labelled with four finalists
(39 min).

**Gate, re-read under `plan-value 1`: set 5 still does not separate from set 4** (set 5 minus set 4, both
`plan-value 1`; teacher v2; no choice unlabelled or of a pruned group):

| Seat | Over the discordant roots | Core held-out, discordant | Core held-out regret (set 5 / set 4 / Hard) |
|---|---|---|---|
| Corp | +0.0028 [−0.0034, 0.0087] (696) | −0.0007 [−0.0180, 0.0173] (53) | 0.0337 / 0.0339 / 0.0371 |
| Runner | −0.0006 [−0.0047, 0.0034] (692) | +0.0022 [−0.0077, 0.0141] (69) | 0.0359 / 0.0354 / 0.0354 |

The Corp's one consistent loss persists: where set 5 draws and set 4 advances (46 roots, +0.044, against 42 and +0.046
under the old value). The leaf fitted at roots still undervalues an advance by the end of the turn, which is what the
end-of-line fit tests.

**End-of-line rows** (`ai-regret label --end-lines`): the core relabelled flat (teacher v2, 32 samples) with recording
on took 2 h 26 min (8,739 s), and its 2,050 labels are identical to the core's, so recording changes nothing it labels.
It recorded **937,110 rows**, 457 a root (8.8 groups × 32 samples × the lines played to the horizon, less the memo's
repeats): Corp 361,630 and Runner 575,480, 7.0 MB compressed (`.tools/`, not committed).

**The fits on those rows** (`ai-fit-evaluation --target end-lines`; the play-out's value from the end-of-turn state the
target, no outcome rows; trained on the core's training deals, held out by deal: Corp 83,389 rows of 196 roots, Runner
127,485 of 270; 323 s, 3 GB; `data/ai/evaluation-v5-lines.json`, `evaluation-v4-lines.json` and the report;
`plan-evaluation` 7 and 8):

| Seat | Arm | Log loss | Mean absolute error |
|---|---|---:|---:|
| Corp | the training rows' mean (a constant) | 0.6474 | 0.2864 |
| Corp | set 4, shipped weights | 0.5420 | 0.2009 |
| Corp | set 4, fitted to the end-of-line values | 0.5246 | 0.2025 |
| Corp | set 5, fitted to the end-of-line values | **0.5003** | **0.1857** |
| Runner | the training rows' mean | 0.6529 | 0.2470 |
| Runner | set 4, shipped weights | 0.5641 | **0.1699** |
| Runner | set 4, fitted to the end-of-line values | 0.5630 | 0.1753 |
| Runner | set 5, fitted to the end-of-line values | **0.5580** | 0.1719 |

Set 5 against each set 4 arm, paired (95% bootstrap over held-out roots, 2,000 draws):

| Seat | Against | Log loss | Mean absolute error |
|---|---|---|---|
| Corp | set 4 shipped | −0.0417 [−0.0598, −0.0241] | −0.0152 [−0.0273, −0.0027] |
| Corp | set 4 refitted | −0.0243 [−0.0341, −0.0156] | −0.0168 [−0.0229, −0.0110] |
| Runner | set 4 shipped | −0.0060 [−0.0157, +0.0049] | +0.0020 [−0.0054, +0.0107] |
| Runner | set 4 refitted | −0.0049 [−0.0075, −0.0026] | −0.0033 [−0.0050, −0.0015] |

The Corp's fit separates from both arms, by more than at roots. The Runner's does not separate from the shipped
weights: set 4's shipped fit (outcomes at Standard's turn starts) already reads end-of-turn states about as well as
anything here, and the refit is no better than it. At the end of the root side's turn the observer never moves next, so
`race-to-move` is always 0 and gets no weight; `punisher-exposure`, near zero at roots, gets weight here (Corp −0.094,
Runner −0.050, standardised).

**Gate, read again under `plan-value 1` on the end-of-line fits** (entrants `hard-set5l-value`, `plan-evaluation 7`,
against `hard-value`, set 4 shipped, and `hard-set4l-value`, `plan-evaluation 8`; `diverge --games 48` on the same games:
505 and 427 Corp, 422 and 211 Runner discordant roots, 1,187 merged, 991 of them already labelled with both choices
recorded and 196 labelled with four finalists, 17 min; teacher v2, no choice unlabelled or of a pruned group):

| Seat | Against | Over the discordant roots | Core held-out, discordant | Core held-out regret (set 5 / other) |
|---|---|---|---|---|
| Corp | set 4 shipped | −0.0060 [−0.0125, +0.0004] (505) | +0.0089 [−0.0049, 0.0221] (49) | 0.0362 / 0.0339 |
| Corp | set 4 refitted | +0.0032 [−0.0037, 0.0106] (427) | +0.0037 [−0.0110, 0.0173] (49) | 0.0362 / 0.0352 |
| Runner | set 4 shipped | −0.0015 [−0.0074, 0.0042] (422) | +0.0015 [−0.0083, 0.0114] (47) | 0.0356 / 0.0354 |
| Runner | set 4 refitted | −0.0025 [−0.0113, 0.0065] (211) | −0.0075 [−0.0172, 0.0023] (25) | 0.0356 / 0.0363 |

**Not met.** No interval clears zero. The Corp against the shipped weights is the nearest yet and has the right sign over
the targeted roots, but the core's held-out roots read the other way, and against the refitted set 4 the Corp's point
is the wrong sign. Removing both confounds did not turn the leaf's better fit into better choices at Hard's settings.

### S4.3: budget scaling on set 5 with plan-value (7 October 2026)

Entrants `hard-set5l-value-x1`, `-x4` and `-x8`: Hard's planner with `plan-value 1` on the end-of-line set 5
(`plan-evaluation 7`) at 1, 4 and 8 times its samples, each against each in both seats on the Core Battle Box:

```bash
scripts/ai-ladder.sh --content gateway-elevation --entrants hard-set5l-value-x1,hard-set5l-value-x4,hard-set5l-value-x8 \
  --deals 400 --batch-deals 48 --stop-when-clear --workers 12
```

3,600 games (no stop: no seat separated), no errors, none capped, 2 h 40 min. Elo against the next smaller budget:

| Seat | ×4 over ×1 | ×8 over ×4 | ×8 over ×1 |
|---|---|---|---|
| Corp | +7 [−17, 28] | −10 [−37, 14] | −3 [−24, 23] |
| Runner | +12 [−13, 36] | +2 [−21, 26] | +14 [−11, 41] |

**Reading: flat; S5 does not start.** No step's lower bound is above zero in either seat. Against S0.3's shipped leaf
(every point at or below ×1) the Runner's points now rise with the budget, and the Corp's do not. By S4.3's rule this
sends the plan back to the end-of-line fit.

**The S4.2 suites** are committed under `data/ai/regret/gateway-elevation-s4.2/`: `teacher-fit` (the set 4 and
teacher-fitted set 5 pairs, with `labels-flat.jsonl.gz`, the 100-root flat sample of S1.7's miss-rate table),
`plan-value` and `end-lines` (the `plan-value 1` pairs). They are not merged into the main suite: a root found by two
pairs keeps one label, whose pruning recorded the choices of the pair that labelled it, so each pair is scored on its
own suite.

### S4.2c: the leaf fitted to rank (7 October 2026)

**Recording.** The end-of-line rows now carry their sample and line (the candidate's group and rank path), so pairs of
end states form on common random numbers. Every line has a row on every sample: a line the memo values gets its row,
and so does one whose game ended inside the turn (`ended: game`, its value the result, which the planner scores
exactly). The core relabelled flat with recording on took 2 h 46 min (9,955 s); its 2,050 labels are identical to the
core's. It recorded **987,180 rows** (947,879 at the turn's end, 39,301 at the game's end), 30,849 of 30,851 lines with
every sample. On 200 held-out core roots each row also has two more play-outs (repeatability, not a ceiling, #117):
the hidden state dealt again as one world for all of a sample's end states (`ObservationDeterminizer.SampleJointly`),
and only the engine's random stream reseeded (`ObservationSampler.Reseeded`).

**The reference order** (#117): two lines of a root ordered by their values' mean difference over every sample (on
common random numbers), counted where it exceeds twice its standard error. Over the held-out deals: Corp 28,716 line
pairs of 129 roots, 10,005 counted; Runner 44,003 of 227, 7,176 counted. It is repeatable:

| Seat | Split halves, counted pairs | Split halves, every pair | Re-dealt second play-out | Reseeded second play-out |
|---|---|---|---|---|
| Corp | 0.995 [0.993, 0.998] | 0.906 [0.885, 0.924] | 0.932 [0.909, 0.954] (57 roots) | 0.985 [0.969, 0.998] |
| Runner | 0.995 [0.992, 0.997] | 0.830 [0.813, 0.847] | 0.920 [0.886, 0.946] (96 roots) | 0.996 [0.993, 0.999] |

**The baseline table, read twice** (gap-weighted accuracy; the first reading is #116's method on these rows: distinct
end states pooled over samples, pairs more than 0.1 apart, up to 50 a root; the second is against the reference order,
on the state pairs of every sample; an independent script reproduces the second):

| Seat | Arm | First reading | Against the reference |
|---|---|---:|---:|
| Corp | set 5, fitted to the end-of-line values | 60.4% | 63.8% |
| Corp | set 4, fitted to the end-of-line values | 56.5% | 63.4% |
| Corp | set 4, general fit (`evaluation-v2`, #116's column) | 55.4% | 63.3% |
| Corp | set 4, the pool's fit (`evaluation-gateway-elevation-v2`, what Hard plays) | 55.1% | **66.6%** |
| Runner | set 5, fitted to the end-of-line values | 64.7% | 74.1% |
| Runner | set 4, fitted to the end-of-line values | 64.5% | 73.9% |
| Runner | set 4, general fit | 63.2% | 71.5% |
| Runner | set 4, the pool's fit | 64.0% | 73.2% |

#116's table measured the general fit as "shipped"; for this pool Hard plays the pool's own fit. **A confound in the
reference:** the teacher scores the horizon with set 4 (`--evaluation 4`), which for this pool is the pool's fit, so
the reference partly rewards agreeing with that leaf four turns on. The pool's fit is the one arm the reference lifts
above the others for the Corp (66.6% against the general fit's 63.3% on the same features).

**The fit** (`ai-fit-evaluation --target pairs`: at most 200 pairs of a sample's distinct end states a training root,
Corp 83,224 and Runner 158,689; linear on the feature difference, both orders, weighted by the gap; then calibrated):
calibrating on the play-out values across roots turned the Corp's slope negative (the level across roots, which a
ranker does not model, outweighed its order), so the slope is now taken within roots (Corp 0.36 and 0.30, Runner 0.44
and 0.43 for sets 4 and 5). Against the reference (`data/ai/evaluation-v5-pairs.report.json`):

| Seat | Arm | State pairs | Mean leaf | Log loss |
|---|---|---|---|---:|
| Corp | set 4, the pool's fit | 0.666 [0.604, 0.725] | 0.673 [0.610, 0.735] | 0.5420 |
| Corp | set 4, fitted to the end-of-line values | 0.634 [0.573, 0.695] | 0.639 [0.577, 0.700] | 0.5243 |
| Corp | set 5, fitted to the end-of-line values | 0.638 [0.581, 0.692] | 0.640 [0.578, 0.697] | 0.5000 |
| Corp | set 4, fitted to rank | 0.585 [0.525, 0.653] | 0.578 [0.514, 0.655] | 1.2912 |
| Corp | set 5, fitted to rank | 0.619 [0.567, 0.674] | 0.615 [0.561, 0.677] | 1.1879 |
| Runner | set 4, the pool's fit | 0.732 [0.703, 0.758] | 0.855 [0.817, 0.889] | 0.5655 |
| Runner | set 4, fitted to the end-of-line values | 0.739 [0.709, 0.768] | 0.852 [0.811, 0.887] | 0.5654 |
| Runner | set 5, fitted to the end-of-line values | 0.741 [0.712, 0.768] | 0.855 [0.817, 0.889] | 0.5603 |
| Runner | set 4, fitted to rank | 0.738 [0.710, 0.765] | 0.865 [0.830, 0.896] | 0.5725 |
| Runner | set 5, fitted to rank | 0.736 [0.708, 0.763] | **0.873 [0.840, 0.903]** | 0.5719 |

Set 5 fitted to rank against the others, paired over roots (state pairs; mean leaf):

| Seat | Against | State pairs | Mean leaf |
|---|---|---|---|
| Corp | set 4, the pool's fit | −0.047 [−0.108, +0.019] | −0.059 [−0.130, +0.015] |
| Corp | set 5, fitted to the end-of-line values | −0.019 [−0.080, +0.048] | −0.025 [−0.097, +0.049] |
| Runner | set 4, the pool's fit | +0.004 [−0.017, +0.024] | +0.018 [−0.005, +0.039] |
| Runner | set 5, fitted to the end-of-line values | −0.005 [−0.018, +0.008] | **+0.018 [+0.004, +0.035]** |

**Fit gate: not met.** On the state pairs, set 5 fitted to rank is not above the baseline in either seat; for the Corp
it is below every value fit, though not separated. The Runner's mean-leaf reading, the order the planner uses, does
improve on the value fits. The calibrated rankers' log loss is poor for the Corp (1.19 and 1.29): a ranker carries no
level across roots, so its calibrated probabilities are often extreme.

**Where this leaves the step.** The Corp's linear ranker is at 62%, under #117's 70%, with the reference repeatable at
99.5%: by the step, the next fit is boosted scalar trees with the pairwise gradient. Before building it, the reference's
dependence on the horizon leaf (above) is the open question: a ranker trained on these values learns, in part, to
agree with the pool's set 4 four turns on.

**The game's-end reference** (the decision after the first reading: no trees on the 4-turn rows). The core relabelled
to the game's end (`--horizon game`, 32 samples, end-of-line recording) took **5 h 0 min** (17,987 s), 1.8 times the
4-turn run, not the 2.5 S1's measurement suggested. No play-out reached the 4,000-decision cap, so no leaf scored any
value: the reference has no leaf in it. The rows are the 4-turn run's end states exactly (987,180, the same lines on
the same samples); only the values differ. Its labels are `hard-model-lines5-screen1-horizon0-set4-…`, not teacher v2.

| Reference | Seat | Held-out roots | Line pairs | Counted (> 2 SE) | Split halves, counted | Split halves, every pair |
|---|---|---:|---:|---:|---|---|
| 4 turns | Corp | 129 | 28,716 | 10,005 | 0.995 [0.993, 0.998] | 0.906 [0.885, 0.924] |
| game's end | Corp | 81 | 19,936 | **3,566** | 0.987 [0.978, 0.993] | 0.779 [0.731, 0.814] |
| 4 turns | Runner | 227 | 44,003 | 7,176 | 0.995 [0.992, 0.997] | 0.830 [0.813, 0.847] |
| game's end | Runner | 151 | 32,800 | **3,097** | 0.980 [0.966, 0.990] | 0.694 [0.671, 0.718] |

Fewer pairs is the price of no leaf: a game's result is 0 or 1, so fewer line pairs separate at twice the paired
standard error (36% of the Corp's 4-turn count, 43% of the Runner's), and the counted ones are as repeatable.

**Every arm against both references** (gap-weighted, the planner's view, mean leaf over the samples, the gate; state
pairs beside it, without samples whose game ended in the turn; the arms of the first reading were fitted on the 4-turn
rows, and the same fits refitted on the game's-end rows are added; `.tools/s42c/arms.py` reproduces the C# report):

| Seat | Arm | 4 turns, mean leaf | Game's end, mean leaf | Game's end, state pairs |
|---|---|---|---|---|
| Corp | set 4, general fit | 0.639 [0.551, 0.725] | 0.604 [0.505, 0.706] | 0.600 |
| Corp | set 4, the pool's fit (shipped) | **0.673** [0.610, 0.735] | 0.624 [0.535, 0.715] | 0.620 |
| Corp | set 4, value-fitted (4-turn rows) | 0.639 [0.577, 0.700] | 0.633 [0.544, 0.720] | 0.628 |
| Corp | set 5, value-fitted (4-turn rows) | 0.640 [0.578, 0.697] | 0.622 [0.536, 0.711] | 0.624 |
| Corp | set 5, fitted to rank (4-turn rows) | 0.615 [0.561, 0.677] | 0.592 [0.523, 0.676] | 0.599 |
| Corp | set 4, value-fitted (game's-end rows) | | **0.645** [0.559, 0.727] | 0.640 |
| Corp | set 5, value-fitted (game's-end rows) | | 0.641 [0.556, 0.725] | 0.633 |
| Corp | set 4, fitted to rank (game's-end rows) | | 0.622 [0.547, 0.706] | 0.636 |
| Corp | set 5, fitted to rank (game's-end rows) | | 0.616 [0.541, 0.704] | 0.628 |
| Runner | set 4, general fit | 0.839 [0.795, 0.876] | 0.726 [0.651, 0.791] | 0.613 |
| Runner | set 4, the pool's fit (shipped) | 0.855 [0.817, 0.889] | 0.661 [0.602, 0.723] | 0.591 |
| Runner | set 4, value-fitted (4-turn rows) | 0.852 [0.811, 0.887] | 0.654 [0.580, 0.726] | 0.594 |
| Runner | set 5, value-fitted (4-turn rows) | 0.855 [0.817, 0.889] | 0.656 [0.586, 0.725] | 0.589 |
| Runner | set 5, fitted to rank (4-turn rows) | **0.873** [0.840, 0.903] | 0.704 [0.634, 0.769] | 0.610 |
| Runner | set 4, value-fitted (game's-end rows) | | 0.667 [0.593, 0.737] | 0.612 |
| Runner | set 5, value-fitted (game's-end rows) | | 0.666 [0.594, 0.736] | 0.608 |
| Runner | set 4, fitted to rank (game's-end rows) | | 0.730 [0.659, 0.792] | 0.626 |
| Runner | set 5, fitted to rank (game's-end rows) | | **0.731** [0.659, 0.794] | 0.617 |

**The confound, measured.** The two references count different pairs, so an arm's own drop mixes the confound with a
harder reference; the arms' differences on one reference do not. The pool's fit leads the Corp's other arms by 0.033 at
4 turns and by 0.002 on the game's end, and against the general fit, the same features with weights fitted to
Standard's outcomes, it goes from +0.034 [−0.019, 0.090] to +0.020 [−0.056, 0.093]. For the Runner the reversal is
clear: the pool's fit reads +0.016 [−0.011, 0.044] over the general fit at 4 turns and **−0.065 [−0.116, −0.016]** on the
game's end, and every arm fitted on the 4-turn rows falls with it (the value fits to 0.654 to 0.656, below the general
fit's 0.726). The 4-turn reference rewarded agreeing with its horizon leaf; a fit to its values learned that agreement.

**Gate (the planner's view against the game's-end reference, above the best value arm with the interval clear): not
met in either seat.**

| Seat | Comparison (game's-end reference, mean leaf) | Difference |
|---|---|---|
| Corp | set 5 fitted to rank − set 4 value-fitted (game's-end rows), the best value arm | −0.030 [−0.130, +0.057] |
| Corp | set 4 value-fitted (game's-end rows) − general fit | +0.041 [−0.028, +0.120] |
| Runner | set 5 fitted to rank − general fit, the best value arm | +0.006 [−0.036, +0.042] |
| Runner | set 5 fitted to rank − set 5 value-fitted (game's-end rows) | **+0.065 [+0.012, +0.129]** |
| Runner | set 4 value-fitted (game's-end rows) − general fit | **−0.059 [−0.109, −0.018]** |

The Runner's rank fit is clear of every arm fitted to play-out values but only level with the general fit; the Corp's
arms all sit between 0.59 and 0.65 on the clean reference, with nothing separated.

**Calibration** (log loss of the held-out values; the ranker's score calibrated by an isotonic fit over all training
rows, which keeps its order): Corp 0.663 against the value fit's 0.500 (4-turn) and 0.693 against 0.512 (game's end,
the game's-end rank fit); Runner 0.570 against 0.560 and 0.617 against 0.541. **No monotone calibration of a ranker is
as good as the value fit's**, since a within-root ranker carries no level across roots; by the decision, a ranker that
reaches the planner takes its tie threshold and static mix on the value fit's scale.

**The boosted scalar trees** (step 6: the Corp's linear arms all sit between 0.59 and 0.65 on the clean reference).
`ai-fit-evaluation --target trees`: `g(set 5)` per side, 200 trees of depth 3, learning rate 0.1, histogram splits over
64 quantile thresholds a feature, Newton steps on the pairwise logistic loss over the game's-end training pairs (as
`--target pairs` forms them: Corp 67,503 pairs over 76,434 states, Runner 135,897 over 142,302), calibrated by an
isotonic fit interpolated between its blocks. Fitted in 6 and 9 s. **Inference: 2.2 µs a state** (score and calibration,
one thread), against set 5's 93 µs extraction, so the leaf's cost is unchanged in practice. The fits and the report are
in `data/ai/s4.2c/` (with the linear arms refitted on the game's-end rows).

| Seat | Arm (game's-end reference, mean leaf) | Accuracy | Trees − arm |
|---|---|---|---|
| Corp | boosted trees | 0.598 [0.489, 0.711] | |
| Corp | set 4, value-fitted (game's-end rows), the best arm | 0.645 [0.560, 0.729] | −0.047 [−0.127, +0.032] |
| Corp | set 5, fitted to rank (game's-end rows) | 0.616 [0.541, 0.704] | −0.018 [−0.145, +0.118] |
| Runner | boosted trees | 0.712 [0.657, 0.759] | |
| Runner | set 5, fitted to rank (game's-end rows), the best arm | 0.731 [0.662, 0.796] | −0.019 [−0.086, +0.051] |
| Runner | set 4, general fit | 0.726 [0.654, 0.790] | −0.014 [−0.082, +0.065] |

On the 4-turn reference the Corp's trees read 0.674, level with the pool's fit (+0.000 [−0.068, +0.067]): the trees
fitted to game results do not inherit the horizon's lift, and on the clean reference they are no better than the
linear arms. They overfit what signal there is: on per-sample pairs of the Corp's game's-end rows they order 59.3% of
training pairs and 53.1% of held-out ones, where the linear fits hold 55% on both (Runner: 56.8% and 53.4%, against
the rank fit's 57.9% and 56.2%). Lighter boosting (60 trees, learning rate 0.05) reads worse on the reference (Corp
0.542, Runner 0.674).

**Reading.** On the reference with no leaf in it, no learned leaf, linear or boosted, value- or rank-fitted, orders the
Corp's end-of-turn states measurably better than another (all between 0.59 and 0.65, 81 held-out roots), and the
Runner's best arms (the rank fit, the general fit, the trees) are level at about 0.71 to 0.73. The per-sample game
result from an end-of-turn state is a weak signal (55% of per-sample pairs ordered by any fit). The gate of S4.2c is
not met in either seat, and the trees do not change that: the limit is what the end-of-turn state says about the game,
not the model's form. The fallback the step kept in view (one opponent turn played out before the leaf, so the leaf
scores a state where exposure has been punished or not) is the next lever; it is not built.

### S4.4: horizon × samples, what ranks and at what cost (8 October 2026)

**The curve.** The planner's-view accuracy of "k samples of horizon h" against the game's-end reference (#117's
order: two lines of a core root ordered by their mean over k samples, common random numbers, credited when they
agree with the order of their game's-end means, gap-weighted, over the pairs the reference counts), from the core's
recorded end-of-line rows, all teacher v2 (lines 5, screen 1), every line on every sample:

```bash
ai-regret label data/ai/regret/gateway-elevation --samples 32 --horizon opponent --lines 5 --screen-turns 1 \
  --roots core-roots.txt --labels labels-core-opponent.jsonl.gz --end-lines end-lines-opponent.jsonl.gz --workers 12
ai-regret horizon-curve data/ai/regret/gateway-elevation --reference end-lines-game.jsonl.gz \
  --horizon "opponent's turn=end-lines-opponent.jsonl.gz" --horizon "4 turns=end-lines.jsonl.gz" --draws 16
```

The opponent's-turn labelling is the one new run (2,050 roots, 87 min); the 4-turn and game's-end rows are S4.2c's.
The turn's-end rows are the game's-end rows' own end-of-turn states scored by the general fit and the pool's fit.
k samples are drawn 16 times and averaged; intervals resample roots (Corp 818 roots, Runner 1,231). Two designs:

- **(a), as the step reads it:** k drawn from all 32 samples against the 32-sample reference. A row that shares its
  samples with the reference reads high (the game's end at k = 32 is 1 by construction, and the 4-turn play-outs start
  from the same sampled states).
- **(b), unbiased:** k drawn from one half of the samples against the reference built from the other half, both halves
  in turn (k up to 16). Nothing in it can read high; at k = 16 the game's-end cell is the reference's own split-half
  reliability.

| Corp, design (b) | k = 4 | k = 8 | k = 16 |
|---|---:|---:|---:|
| Turn's end, general fit | 0.582 | 0.582 | 0.581 |
| Turn's end, pool's fit | 0.601 | 0.600 | 0.599 |
| Opponent's turn, pool's fit | 0.657 | 0.670 | 0.676 |
| 4 turns, pool's fit | 0.759 | 0.792 | **0.820** [0.787, 0.847] |
| Game's end | 0.753 | **0.812** [0.782, 0.838] | 0.855 |

| Runner, design (b) | k = 4 | k = 8 | k = 16 |
|---|---:|---:|---:|
| Turn's end, general fit | 0.685 | 0.698 | 0.708 [0.683, 0.731] |
| Turn's end, pool's fit | 0.667 | 0.677 | 0.685 |
| Opponent's turn, pool's fit | 0.679 | 0.696 | 0.707 |
| 4 turns, pool's fit | 0.672 | 0.709 | 0.737 [0.710, 0.762] |
| Game's end | 0.632 | 0.674 | 0.711 [0.684, 0.737] |

| Design (a), k = 4 / 8 / 16 / 32 | Corp | Runner |
|---|---|---|
| Turn's end, general fit | 0.588 / 0.589 / 0.588 / 0.588 | 0.738 / 0.759 / 0.774 / 0.785 |
| Turn's end, pool's fit | 0.611 / 0.612 / 0.610 / 0.610 | 0.725 / 0.743 / 0.752 / 0.763 |
| Opponent's turn, pool's fit | 0.672 / 0.687 / 0.696 / 0.701 | 0.742 / 0.766 / 0.785 / 0.793 |
| 4 turns, pool's fit | **0.806** / 0.850 / 0.885 / 0.908 | 0.773 / **0.840** / 0.889 / 0.922 |
| Game's end | 0.864 / 0.949 / 0.995 / 1 | **0.822** / 0.928 / 0.993 / 1 |

Intervals are about ±0.03 to ±0.05 throughout.

**The cost.** Measured directly rather than composed from S0.1 and S0.4: `ai-regret decision-cost` times
`RolloutTeacher.Evaluate` (teacher v2, lines 5, screen 1, so every candidate group at the teacher's count) on 41
turn-action roots of the core (`--roots`, the first root not timed), at 4 samples, one thread, the machine otherwise
idle. Corp roots average 13.2 candidate groups, Runner roots 10.5. A root's cost is taken as linear in its samples (each
sample's play-outs are independent), so a cell's cost is the k = 4 cost times k / 4.

| Horizon | Corp, mean / p95 at k = 4 | Runner, mean / p95 at k = 4 | Corp / Runner, one candidate, one sample (mean) |
|---|---:|---:|---:|
| Turn's end | 1.49 s / 6.2 s | 0.91 s / 3.4 s | 28 ms / 22 ms |
| Opponent's turn | 1.98 s / 6.7 s | 1.20 s / 3.7 s | 38 ms / 29 ms |
| 4 turns | 4.11 s / 12.0 s | 2.78 s / 6.1 s | 78 ms / 66 ms |
| Game's end | 7.98 s / 26.0 s | 6.26 s / 9.8 s | 151 ms / 149 ms |

S5.0's expected cuts, as a second column: the trace's items S5.0 targets (the state hash, the invariant check and the
working state's build inside `ApplyCore`, `BehaviorStaticModifierProjection.Sum`, the `TurnFactsState` copies) are
about 24% of all time, so a cell costs at least 0.76 of the figure above after S5.0, if every one of them goes.

**The reading (a reading, not a pass).** The cheapest cell above 80% in the planner's view, with its wall time per
turn-action decision at the teacher's count (mean / p95; after S5.0's cuts):

| Seat | Design (b) | Design (a) |
|---|---|---|
| Corp | game's end, k = 8: 0.812; 16.0 s / 52 s (12.1 s / 39 s); 4 turns at k = 16 reads 0.820 at the same cost (16.4 s / 48 s) | 4 turns, k = 4: 0.806; 4.1 s / 12 s (3.1 s / 9.1 s) |
| Runner | none: the best is 4 turns at k = 16, 0.737, level with the turn's end (0.708) and the game's end (0.711); 11.1 s / 25 s | 4 turns, k = 8: 0.840; 5.6 s / 12 s (4.2 s / 9.3 s) |

No cell under one second reaches 80% in either seat or design: at the teacher's count no cell fits at all (the
cheapest, the turn's end at k = 4, is 1.5 s and 0.9 s on the mean). What fits is set by the beam S5.1 ships: at
S5.1's width of 4 candidates and the per-candidate costs above, one sample of 4 turns costs about 0.31 s for the
Corp and 0.27 s for the Runner on the mean, so the one-second budget buys about 3 samples of 4 turns (Corp 0.759 and
Runner 0.672 at k = 4 in design (b)), 6 to 8 of the opponent's turn (about 0.67 and 0.70), or 1 to 2 of the game's end
(below 0.75), before p95 is counted. The best that fits is therefore 4 turns at about 3 samples for the Corp; for the
Runner every horizon is level, so the cheapest (the turn's end) loses nothing.

**Hard's cell for S5, as read here:** the Corp plays out 4 turns, with as many samples as S5.1's beam leaves inside
the second (about 3 at width 4 today, more after S5.0); the Runner stops at the turn's end, the cheapest cell, since no
horizon ranks its candidates better. Two things S5.1 checks rather than assumes: the 4-turn row ends on the pool's
fit, where S5.1 plans the general fit, and the k = 3 cell is read off the curve, not measured.

**What it says.**

- **The Corp's question is the horizon, not the samples.** At the turn's end the Corp's accuracy is the same at 4
  samples and at 32 (0.58 to 0.61); one opponent turn adds about 7 points; 4 turns or the game's end add about 20.
- **The Runner's candidates are mostly noise to every horizon.** In design (b) every cell lies between 0.63 and 0.74,
  and the game's end itself, 16 samples against the other 16, reads 0.711: the reference's own split-half reliability
  is below the 80% the step asks for. Design (a)'s Runner cells above 80% are the ones that share their samples with
  the reference.
- **The opponent's turn is not where the Corp's signal is.** The fallback S4.2c kept in view (one opponent turn played
  out before the leaf) reaches 0.676 at k = 16 in design (b), about a third of the way from the turn's end to 4 turns.

**S4.3 re-read.** S4.3's entrants were Hard's planner at the turn's-end leaf with 1, 4 and 8 times its samples: the
table's turn's-end row. That row is flat in k for the Corp (0.588 at 4 samples and at 32) and rises slowly for the
Runner (0.738 to 0.785 in design (a), 0.685 to 0.708 in (b)), which is what S4.3's ladder showed: the Corp's points did
not move with the budget and the Runner's rose without separating. More samples of the turn-end leaf buy almost
nothing; the horizon is the lever.

**Notes on the run.**

- **The opponent's horizon is `--horizon opponent`, not the step's `--horizon 1`.** `TurnNumber` counts rounds and
  increments when the Runner's turn ends, so `--horizon 1` from a Runner root stops at the end of the Runner's own
  turn. `opponent` counts player turns: it stops where the root side's next turn begins, for either seat.
- **The opponent's-turn and 4-turn rows end on the pool's fit**, the teacher's leaf for this pool (S1.5's confound): their
  accuracy is the horizon and that leaf together. The game's-end row has no leaf.
- **`--horizon turn`** (the play-out stops at the root side's turn end) was added for the cost probe; the turn's-end
  accuracy is read from the recorded end-of-turn states, not from a fourth labelling.

### S4.5: the apprentice at the root (8 October 2026)

**Gate not met; Standard stays the heuristic in both seats, and the Corp keeps its 3×3 planner.** The apprentice
orders the teacher's choices better on held-out roots in both seats, and in play the Runner's apprentice banks credits
and loses: the teacher it learned from (4 turns and the pool's fit) does not punish that.

**The model.** A scalar scorer `g(root, candidate)` over a candidate's terms (`ApprenticeFeatures`: the action's kind,
the heuristic's band, score and rank, the card's class, cost and agenda points, the target server and its ICE, credits
moved and after) and set 5 for the root, with kind × root interactions for the linear arm. Rows are every labelled turn
root of the suite as the heuristic sees it (`standard-heuristic`, Standard with no planner): 79,827 groups over 6,759
roots, up to 24 pairs a root weighted by the value gap, game and pruned groups at their values; held out by deal.

```bash
ai-fit-evaluation --target apprentice --suite data/ai/regret/gateway-elevation --output-dir <dir> --pairs-per-root 24 --trees 200 --workers 12
```

Pairwise accuracy against the teacher's order (teacher v2 labels), gap-weighted, on held-out pairs:

| Seat, roots | Heuristic | Apprentice, linear | Apprentice, trees | Trees − heuristic |
|---|---:|---:|---:|---:|
| Corp, core held-out (121) | 0.616 | 0.642 | 0.684 | +0.067 [+0.029, +0.106] |
| Corp, every held-out (850) | 0.576 | 0.606 | 0.639 | +0.063 [+0.040, +0.086] |
| Runner, core held-out (224) | 0.612 | 0.664 | 0.676 | +0.064 [+0.037, +0.092] |
| Runner, every held-out (711) | 0.617 | 0.661 | 0.684 | +0.066 [+0.050, +0.082] |

The linear arm is clearly under the teacher's order, so the trees go forward (200 trees, the pairwise gradient of
S4.2c's `BoostedTreeScorer`): `data/ai/apprentice-v1.json`, embedded, with its report. **Inference:** 101 µs (Corp)
and 69 µs (Runner) a root on precomputed features, every candidate included; in play, with its feature extraction,
237 µs a turn-action decision it applies to (`engine-bench --profile-game`, 8 box games, the
`apprentice` segment), against the step's 50 µs target.

**Use.** `apprentice 1` re-orders the heuristic's top priority band of a turn action by `g`; priorities and vetoes are
untouched. Off in every profile; the entrants are `standard-heuristic` and `standard-apprentice` (`RatingLadder`).

**Regret** (`ai-regret score`, teacher v2 labels, held-out, the pair scored paired; `--extend-pruned` first labelled on
full samples the 160 pruned Corp groups the two versions chose, so neither is scored on a pruned value; the Runner had
none). The labels file now carries those 160 groups; no core root had one, so the core's figures are unchanged.

| Seat | Roots | Apprentice | Heuristic | Apprentice − heuristic |
|---|---|---:|---:|---:|
| Corp | core held-out (196) | 0.0301 | 0.0329 | −0.0028 [−0.0069, +0.0010] |
| Corp | core held-out, discordant (60) | | | −0.0091 [−0.0218, +0.0034] |
| Corp | every held-out (1,112) | 0.0492 | 0.0569 | −0.0077 [−0.0134, −0.0028] |
| Corp | every held-out, discordant (391) | | | −0.0219 [−0.0381, −0.0080] |
| Corp | the pair's `diverge` roots (650, 48 games) | | | −0.0077 [−0.0143, −0.0014] |
| Runner | core held-out (270) | 0.0325 | 0.0349 | −0.0024 [−0.0062, +0.0014] |
| Runner | core held-out, discordant (140) | | | −0.0047 [−0.0118, +0.0027] |
| Runner | every held-out (885) | 0.0334 | 0.0369 | −0.0034 [−0.0059, −0.0009] |
| Runner | every held-out, discordant (466) | | | −0.0065 [−0.0113, −0.0020] |
| Runner | the pair's `diverge` roots (1,476) | | | −0.0111 [−0.0140, −0.0083] |

Live Standard on the core held-out roots: Corp 0.0371 (the apprentice is below it, −0.0069 [−0.0127, −0.0014]), Runner
0.0349 (the Runner's Standard is the heuristic). The `diverge` roots were labelled for the pair (1,391 new, 735 reused,
24 samples, horizon 4, `--decide 8 --record 24 --prune 4`).

**Ladders**, three entrants each against each in both seats (`standard-heuristic`, `standard-apprentice`, `standard`):

| Pool | Seat | Apprentice − heuristic | Heuristic − Standard |
|---|---|---:|---:|
| Box, 400 deals (3,600 games, 18 min) | Corp | +24 [−3, +50] | −44 [−70, −20] |
| Box | Runner | **−248 [−277, −223]** | 0 [−21, +24] |
| Gateway, 240 deals (2,160 games, 10 min) | Corp | −12 [−45, +20] | −97 [−131, −63] |
| Gateway | Runner | **−371 [−407, −345]** | 0 [−30, +36] |

The apprentice Runner scores 8% on both pools. No errors and no capped games.

**Puzzles** (`ai-puzzles run --entrant`): the apprentice passes 31/37 on the box set and 4/5 on the NSG set, against the
heuristic's 32/37 and 5/5 (live Standard: 31/37 and 5/5). It gains run-targeting (5/5 against 3/5, the two teacher
puzzles the heuristic misses) and loses punisher-risk (7/9 against 9/9) and an economy puzzle; every new failure is
"Gain 1 credit" or a run into an unknown remote with a grip an ambush flatlines.

**Why the Runner loses: it banks credits.** In 12 sample games against the heuristic (`ai-runner-diagnosis`) the
apprentice Runner ends on 15.5 credits on average against the heuristic's 3.4, with 0.8 agenda points against 3.3. Its
discordant choices on the pair's `diverge` roots are mostly "Gain 1 credit" over a draw (189 roots), a run (185), an
ability (174), a card played (133) or installed (124), and the teacher rates each of those level or slightly better
(−0.001 to −0.015 a root). The teacher plays out 4 turns and scores the end with the pool's fit; over 4 turns a banked
credit costs nothing the leaf sees, and the leaf values credits. The apprentice learned the teacher's order faithfully,
and the order is wrong in this way. This is S4.4's warning made concrete: a 4-turn horizon ending on the pool's fit is
not the game's end.

**Where the apprentice's order differed from the teacher's most** (its blunder list, for S6): on every held-out root
it is more than 0.02 worse than the heuristic at 100 Corp and 100 Runner roots (better at 124 and 143). The Corp's are
mostly "Gain 1 credit" or a different install where the heuristic installs (40 roots), and installs or advances where
the heuristic plays an operation; the worst four lose 0.33 to 0.42 a root (an install, an operation, an advance where
the heuristic plays a card). The Runner's are "Gain 1 credit" where the heuristic plays, draws, runs, installs or uses an
ability (at least 43 roots), and runs on a remote where the heuristic draws.

**Corp Standard's planner stays.** Standard with its 3×3 planner off is below live Standard on both pools (box −44
[−70, −20], Gateway −97 [−131, −63]), so the planner is worth keeping on Corp Standard.

**Cost of a decision** (8 box self-play games each, one thread): live Standard 2,001 µs a decision (the Corp's planner
1,710 µs of it), the heuristic 297 µs, the apprentice 311 µs. Every Standard budget holds; nothing ships, so
`PolicyPerformanceTests` are unchanged (they pass in bot-check).

**Next.** The apprentice is only as good as its teacher's order. A refit on the core's game's-end labels (S4.2c's
recording, 2,050 roots, every line on every sample) would teach it the order that whole games reward; it is not run
here.

### S1.8, the core: teacher v3 is the suite's teacher (8 October 2026)

**Teacher v3** is teacher v2's search played to the game's end and scored by the result: the line search (beam 5,
a one-turn screen on a quarter of the samples, two finalists), the live Standard opponent (`hard-model`), 32 samples,
no leaf. `RegretLabels.VersionOf` names it `v3` while the live versions are Corp v31 and Runner v28.

**The files** (`data/ai/regret/gateway-elevation`):

- `labels.jsonl.gz`: the core's 2,050 roots labelled by v3 (S4.2c's game's-end relabel, every group on all 32
  samples, none pruned), and the 6,855 targeted roots at v2 until S1.8 relabels them, each label naming its teacher.
- `labels-v2.jsonl.gz`: the whole suite at v2 as it stood (with S4.5's 160 extended Corp groups);
  `labels-v2-repeat*` and `labels-v2-targeted-repeat*`: v2's noise floors on the core and on targeted roots.

**Scoring reads one teacher.** `ai-regret score` refuses roots labelled by more than one teacher and names them;
`--teacher-version V` keeps the roots that teacher labelled. A held-out read of the whole suite is therefore either
the core (v3) or the targeted roots (`--teacher-version v2`) until those are relabelled.

**bot-check's line** reads the core's held-out roots on v3 (`--teacher-version v3`):

| Version | Teacher v3, core held-out | Teacher v2, the same roots (before) |
|---|---|---|
| Corp v31 (196 roots) | 0.0579 [0.0459, 0.0719] | 0.0371 [0.0301, 0.0455] |
| Runner v28 (270 roots) | 0.0591 [0.0494, 0.0675] | 0.0349 [0.0291, 0.0404] |

The two columns are different labellings and are not compared: v3's values are win rates at the game's end, where
v2's are a 4-turn play-out ending on the pool's fit, so their scales differ. From here every regret on the core is v3.

**S1.3's table on the core at v3** (`--core --teacher-version v3`, all 2,050 core roots; the targeted roots wait for
their relabel):

| Comparison | Teacher v3, the core |
|---|---|
| Runner v24 − v25 | +0.0033 [0.0019, 0.0050] |
| Runner v24 − v26 | +0.0041 [0.0026, 0.0058] |
| Runner v27 − v28 | +0.0014 [0.0000, 0.0029] |
| Runner v26 − v27 | 0.0000 |
| Corp v28 − v29 | +0.0003 [−0.0005, 0.0010] |
| Corp v28 − v30 | +0.0004 [−0.0028, 0.0030]; discordant (95) +0.0033 [−0.0257, 0.0303] |
| Corp v29 − v30 | +0.0001 [−0.0030, 0.0031]; discordant (78) +0.0012 [−0.0317, 0.0296] |
| Corp v30 − v31 | 0.0000 |

| Version (Standard) | Regret, core | Turn | Run | Held out |
|---|---|---|---|---|
| Runner v24 | 0.0696 [0.0653, 0.0736] | 0.0808 | 0.0190 | 0.0692 |
| Runner v25 | 0.0663 [0.0620, 0.0704] | 0.0768 | 0.0183 | 0.0628 |
| Runner v26, v27 | 0.0655 [0.0615, 0.0694] | 0.0759 | 0.0183 | 0.0628 |
| Runner v28 | 0.0640 [0.0598, 0.0677] | 0.0741 | 0.0183 | 0.0591 |
| Corp v28 | 0.0691 [0.0624, 0.0773] | 0.0934 | 0.0272 | 0.0596 |
| Corp v29 | 0.0688 [0.0618, 0.0769] | 0.0934 | 0.0265 | 0.0598 |
| Corp v30, v31 | 0.0687 [0.0618, 0.0760] | 0.0932 | 0.0265 | 0.0579 |

**The Runner's ordering holds at v3**: v24 below v25 and v26, and v28 above v27, each separated, by margins like v2's
on the core (+0.0033, +0.0038, +0.0011). **The Corp's does not show on the core**, as it did not at v2 (the core holds a
third of the Corp's discordant roots, S1.7); its gate is read once the S1.6 Corp roots are relabelled at v3.

**The Corp's 3×3 planner on v3** (core held-out roots, S4.5b's run): live Standard against the heuristic alone
+0.0029 [−0.0049, +0.0110] (standard 0.0579, the heuristic 0.0550), level, where v2 had the planner worse. The ladder
has it ahead (+36 to +97 Elo); the suite at v3 no longer disagrees, it cannot separate the two.

**Still to do in S1.8:** the S1.6 Corp roots relabelled at v3 (about 1.8 times their v2 labelling), the 26 certified
puzzles re-certified at v3, and the noise floor measured again on the core.

### S4.5b: the apprentice on teacher v3 (8 October 2026)

**Gate not met in either seat; Standard stays the heuristic.** On v3 labels the apprentice no longer beats the
heuristic's order, and in play it is far worse in both seats: the Corp's builds remotes and leaves the centrals open,
the Runner's runs recklessly.

**The diagnostic** (the core's turn roots; a choice's value is its 32-sample game result at v3, its 4-turn play-out
ending on the pool's fit at v2):

| Seat, roots | Teacher | "Gain 1 credit" ranked best | In the top two | Choices ranked above it | Within 1 SE of the best |
|---|---|---:|---:|---:|---:|
| Corp, 518 | v2 | 10.0% | 28.4% | 0.376 | 28.6% |
| Corp, 518 | v3 | 11.4% | 46.5% | 0.283 | 22.4% |
| Runner, 1,006 | v2 | 12.2% | 27.8% | 0.378 | 52.6% |
| Runner, 1,006 | v3 | 13.0% | 38.1% | 0.330 | 41.9% |

Teacher v3 does not rank a credit worse than v2 does: it ranks it best as often and higher on average. What v2 did was
put it level with the best more often (within one standard error at 52.6% of the Runner's roots against 41.9%), which a
pairwise fit weighted by the gap reads as "no worse". The bias S4.5's Runner learned is that flatness, not a credit
ranked first.

**The fit** (`ai-fit-evaluation --target apprentice --teacher-version v3 --version 2`): the core's v3 turn roots only,
1,524 roots and 16,902 rows (S4.5 had 6,759 roots at v2), 90 s. On its held-out pairs:

| Seat | Arm taken forward | Pairwise − heuristic | Top-band regret − heuristic |
|---|---|---:|---:|
| Corp | linear | +0.031 [−0.045, +0.094] | −0.0181 [−0.0359, +0.0005] |
| Runner | trees | +0.000 [−0.025, +0.025] | +0.0036 [−0.0042, +0.0121] |

`data/ai/apprentice-v2.json`, embedded; `apprentice N` now names the document (1 is S4.5's, 2 this one), so
`standard-apprentice` is the latest and `standard-apprentice-v1` S4.5's.

**Regret** (`ai-regret score`, teacher v3, the core's held-out roots, paired):

| Seat | Apprentice v2 | Heuristic | Apprentice v1 | Standard | v2 − heuristic | Discordant |
|---|---:|---:|---:|---:|---|---|
| Corp (196) | 0.0451 | 0.0550 | 0.0474 | 0.0579 | −0.0099 [−0.0218, +0.0019] | −0.0211 [−0.0469, +0.0024] (92) |
| Runner (270) | 0.0622 | 0.0591 | 0.0578 | 0.0591 | +0.0030 [−0.0038, +0.0096] | +0.0052 [−0.0070, +0.0172] (156) |

S4.5's apprentice reads better than the heuristic on the Corp's v3 roots too (heuristic − v1 +0.0077 [+0.0014,
+0.0139]); neither apprentice is separated from the heuristic in the Runner seat.

**Ladders** (three entrants each against each, both seats):

| Pool | Seat | Apprentice v2 − heuristic | Heuristic − Standard |
|---|---|---:|---:|
| Box, 400 deals (3,600 games, 25 min) | Corp | **−216 [−239, −185]** | −36 [−65, −10] |
| Box | Runner | **−145 [−172, −127]** | 0 [−20, +29] |
| Gateway, 240 deals (2,160 games, 12 min) | Corp | **−244 [−276, −208]** | −95 [−126, −63] |
| Gateway | Runner | **−262 [−296, −233]** | 0 [−35, +36] |

No errors and no capped games.

**What the apprentices do in play** (the box games, `ai-runner-diagnosis` and `ai-lint`):

- **Runner:** it no longer banks credits (8.1 at the game's end against the heuristic's 5.4; S4.5's ended on 15.5), but
  it runs more (1.16 runs a turn against 0.92) and flatlines itself in breaches 75 times in 1,200 games against 11,
  and scores 1.4 fewer agenda points a game (3.6 against 5.0). It wins 28% of its games against the heuristic's 48%.
- **Corp:** it leaves a central without ICE while its remotes grow in 0.99 lints a game against the heuristic's 0.08,
  protects an empty remote 0.51 times a game against none, and lets Archives be farmed twice as often (0.28 against
  0.14). It scores 35% across the ladder against the heuristic's 68%.

**Puzzles:** 31/37 and 4/5 (the heuristic 32/37 and 5/5). **Cost:** 416 µs a decision (the apprentice step 344 µs where
it applies) against the heuristic's 297 µs; within Standard's budgets.

**Reading.** Both apprentices read level or better than the heuristic on the suite and lose heavily on the ladder, in
different ways each time. The suite asks one question per root, on states the heuristic reached; a policy that
re-orders the heuristic's top band at every turn reaches states the suite never sampled (a Corp with three remotes and
open centrals, a Runner on its fourth run of the turn) and compounds small errors there. A per-root regret below the
heuristic's says nothing about that, whichever teacher labels the roots. The apprentice is set aside in both seats;
before it returns, the rows would need the apprentice's own states (its games' roots labelled and added, round by
round), not a better teacher alone. Standard stays the heuristic in both seats, and the Corp keeps its planner.

### S4.6: run choices, the Runner's own curve (8 October 2026)

**Reading: no cell beats the heuristic's own run choices; Runner Hard keeps Standard's run choices.**

**The roots:** the core's 224 Runner run-choice roots (165 continue or jack out, 59 trash or not). **The rows:** the
existing end-of-line recordings (teacher v3's game's end, S4.2c's 4 turns, S4.4's opponent's turn) and one new recording
at the run's end (`--horizon run`, new: the play-out stops where the run in progress at the root ends and the pool's fit
scores that state; 224 roots, under a minute). The turn's end is read from the
game's-end rows' end-of-turn states, as in S4.4.

```bash
ai-regret label data/ai/regret/gateway-elevation --samples 32 --horizon run --lines 5 --screen-turns 1 --roots run-roots.txt \
  --labels labels-run.jsonl.gz --end-lines end-lines-run.jsonl.gz --workers 12
ai-regret score data/ai/regret/gateway-elevation --version runner-heuristic-v28 --side runner --core --teacher-version v3 --choices choices.jsonl
ai-regret horizon-curve data/ai/regret/gateway-elevation --reference end-lines-game.jsonl.gz --kind run --horizon "run's end=end-lines-run.jsonl.gz" \
  --horizon "opponent's turn=end-lines-opponent.jsonl.gz" --horizon "4 turns=end-lines.jsonl.gz" --choices choices.jsonl --choice-version runner-heuristic-v28
```

**The planner's-view accuracy is nearly unreadable here:** the game's-end reference separates 17 pairs of choices over
the 224 roots on all 32 samples, and 24 on halves. Run choices are mostly level at the game's end. On those pairs, design
(b): the turn's end 0.66 to 0.75, the run's end 0.63 to 0.65, the opponent's turn 0.64 to 0.73, 4 turns 0.64 to 0.66,
the game's end 0.57 to 0.65, every interval about ±0.18. No cell reaches 80%.

**Pick regret** (`--choices`, new: each cell picks its best choice on one half of the samples and the other half's game
results score the pick, against the heuristic's own choice scored on the same halves, paired by root; design (b)):

| Cell | k = 4 | k = 8 | k = 16 |
|---|---|---|---|
| The heuristic's choice (Runner v28) | 0.0275 [0.0218, 0.0332] | | |
| Run's end | +0.0047 [+0.0004, +0.0095] | +0.0037 [−0.0007, +0.0085] | +0.0035 [−0.0011, +0.0085] |
| Turn's end, general fit | +0.0056 [+0.0010, +0.0103] | +0.0043 [−0.0002, +0.0089] | +0.0021 [−0.0024, +0.0066] |
| Opponent's turn | +0.0056 [+0.0013, +0.0099] | +0.0049 [+0.0005, +0.0093] | +0.0025 [−0.0022, +0.0071] |
| 4 turns | +0.0068 [+0.0022, +0.0117] | +0.0058 [+0.0009, +0.0109] | +0.0052 [−0.0004, +0.0109] |
| Game's end | +0.0054 [+0.0006, +0.0104] | +0.0050 [−0.0003, +0.0106] | +0.0056 [−0.0011, +0.0128] |

(The cells are each one's regret minus the heuristic's: positive is worse.) Every cell is worse than the heuristic at 4
samples and none is better at 16.

**Cost** (`ai-regret decision-cost`, 40 of the roots, 4 samples, one thread; 2.0 choices a root):

| Horizon | Mean | p95 |
|---|---:|---:|
| Run's end | 8 ms | 26 ms |
| Turn's end | 35 ms | 73 ms |
| Opponent's turn | 74 ms | 133 ms |
| 4 turns | 291 ms | 572 ms |
| Game's end | 744 ms | 1,479 ms |

Inside 200 ms: the run's end, the turn's end, and the opponent's turn at 4 samples (about 8 at the mean). None of them
ranks the Runner's run choices better than the heuristic does, so a play-out at a run choice would spend Hard's time
to choose worse. S5.2's Runner Hard keeps Standard's run choices, and its turn actions are Standard's decider too
(S4.4), so Runner Hard has nothing to plan on this pool: the record for S5.2 is that Runner Hard is Standard's Runner
until a horizon ranks something.

### S1.8, the rest: the puzzles, the noise floor and the Corp's targeted roots at v3 (8 and 9 October 2026)

**Recertification** of the 26 teacher-certified puzzles at 128 samples with teacher v3, the game's end (S1.5's rule:
the best group passes the puzzle, its standard error is at most 0.04, and every failing group is 0.15 or more behind):
**7 hold**. Of the 14 gated ones, 6 hold (`teacher-9becf188`, `-acda6263`, `-ad565c84`, `-d031e97d`, `-df4609f1`,
`-e0d88291`) and 8 fail and move to a new `teacher-v3` split, out of the gate (`ai-puzzles run --split teacher-v3`).
None fails because its accepted action is no longer the best:

- the lead falls under 0.15 (5): `teacher-4b40e915` (0.148), `-47f84833` (0.141), `-e311a6ac` (0.047), and two where
  the choice barely moves the result, `-9316ce82` (the best group wins 1.6%, the rejected action 0.0%) and `-e5d97a1a`
  (the best 91.4%, the rejected action 0.016 behind);
- the best group's standard error is over 0.04 near an even game (2): `teacher-bfad8833` (0.609 ± 0.043) and
  `-cb2c69f6` (0.617 ± 0.043);
- both (1): `teacher-9bcefcf7` (0.477 ± 0.044, lead 0.141).

The split is named for the teacher the puzzles failed, as `teacher-v1` and `teacher-v2` are (the step's text said
`teacher-v2`, which already names v2's failures). Of the `teacher-v2` puzzles, one holds at v3 (`teacher-b39f5b92`,
lead 0.164) and stays out of the gate; three have v3's best group failing the puzzle (`teacher-20e668e7`, `-4da9c5de`,
`-93609fc4`). The two `teacher-v1` puzzles fail again.

**The gated box set is now 29 puzzles** (26 tuning, 3 held out). Standard (Corp v31, Runner v28) passes 28 of them;
it passed 31 of the 37 before, and five of its six failures are among the eight that moved. The one it still fails,
`teacher-e0d88291` (held out), holds at v3 with a lead of 0.867. On the `teacher-v3` split Standard passes 3 of 8.

**The noise floor at v3** (`labels-v3-repeat.jsonl.gz`, 200 core roots: the 44 of the S1 repeat's roots in the core and
156 drawn at random, labelled again with repeat seed 2; 58 minutes):

| Teacher, roots | Best group differs | Tied best shared counts as agreeing | Flip cost: mean, median, 90th | Spread | Median SE |
|---|---:|---:|---|---:|---:|
| v3, 200 core roots | 62% | 47.5% | 0.048, 0.031, 0.125 | 0.163 | 0.070 |
| v3, the 44 S1 repeat roots | | 65.9% | 0.055, 0.031, 0.125 | 0.168 | 0.074 |
| v2, the same 44 roots | | 65.9% | 0.023, 0.011, 0.060 | 0.129 | 0.034 |
| v2, the S1 repeat's 145 roots | 61% | 60.0% | 0.025, 0.009, 0.071 | 0.122 | 0.032 |

(The flip cost is the first labelling's best minus its value of the second's best, over every root, agreeing ones at
zero; the spread is a root's best minus its worst group in the first labelling. The first column is
`ai-regret label --repeat`'s count, which breaks ties; the second counts two labellings that share a tied best group as
agreeing.) A v3 value is a win rate over 32 games, a multiple of 1/32, so half the roots have a tied best group and a
group's standard error is about twice v2's. On the roots both teachers repeated, the best group moves as often under
either, and a flip costs about a third of a root's spread under v3 against a fifth under v2. The floor is the same
size as v2's for agreement and larger in value: a single root's best group under v3 says little on its own, and
regret, compared paired on the same labels over many roots, is what v3 is read through, as before.


**The Corp's targeted roots at v3** (`labels.jsonl.gz`): the 2,518 S1.6 Corp roots relabelled by teacher v3 with
their v2 labelling's adaptive settings (8 deciding samples, 24 recording for the best three and both chosen groups,
pruned otherwise) and the same seeds, played to the game's end: 5 h 44 min on 12 workers, about 1.9 times their v2
labelling. Their v2 labels are replaced; the suite is now 4,568 roots at v3 (the core's 2,050 and these) and 4,337 at
v2 (the other targeted and finding roots, 1,609 of them the Corp's). The 190 pruned groups the Corp's heuristic alone
chose were then labelled on their roots' recording samples (`score --extend-pruned`), so no comparison below reads a
pruned value; no Corp version's regret moved with them.

**S1.3's table for the Corp at v3** (`score --teacher-version v3`, the 3,336 Corp roots v3 labels, Standard):

| Comparison | Discordant roots | Over the discordant roots, v3 | Every Corp root at v3 (3,336) | v2 over the discordant roots (S1.6) |
|---|---:|---|---|---|
| Corp v29 − v30 | 2,107 | +0.0019 [−0.0052, 0.0090] | +0.0012 [−0.0035, 0.0058] | +0.0180 [0.0120, 0.0243] (2,198) |
| Corp v28 − v30 | 2,613 | **+0.0125 [0.0060, 0.0193]** | **+0.0098 [0.0044, 0.0151]** | +0.0231 [0.0176, 0.0287] (2,717) |
| Corp v28 − v29 | 506 | **+0.0568 [0.0414, 0.0726]** | **+0.0086 [0.0063, 0.0110]** | +0.0451 [0.0332, 0.0593] (519) |
| Corp v30 − v31 | 0 | | 0.0000 | |

**The agenda-hold rule at v3** (S1.6's split of the v29 − v30 discordant roots by whether each choice installs an
agenda in a remote):

| Discordant roots (v29 − v30) | Roots | Teacher v3 | v30 better / v29 better | Teacher v2 (S1.6) |
|---|---:|---|---|---|
| v29 installs an agenda in a remote, v30 holds it | 1,163 | −0.0027 [−0.0147, 0.0092] | 431 / 458 | +0.0241 [0.0141, 0.0340] (1,201) |
| No agenda install | 896 | +0.0073 [−0.0002, 0.0156] | 335 / 281 | +0.0112 [0.0063, 0.0167] (945) |
| Both install an agenda | 36 | −0.0191 [−0.0729, 0.0417] | 12 / 18 | −0.0126 [−0.0683, 0.0398] (39) |
| v30 installs one, v29 does not | 12 | +0.1007 [0.0035, 0.2014] | 6 / 4 | +0.0356 [−0.0286, 0.0990] (13) |

**Reading.** Corp v29's run fix (not spending LEO's end-the-run ability where the ICE ahead stops the run anyway)
holds at v3, larger than at v2, and so does v28 against v30. **v30's agenda hold does not:** played to the game's end,
holding the agenda where v29 installs it is level (−0.0027, with v29 better at slightly more roots), where v2 had it
worth +0.024 a decision. That is S1.5's confound: v2 scored the fourth turn's position with the pool's fit, so its value
of holding an agenda was what that fit makes of an agenda left in a remote four turns on, not what the rest of the game
does with it. The ladder, which has no leaf, had v30 over v29 by +50 Elo [10, 96] (S1's table); v3 reads the pair
level, not reversed, so the suite no longer contradicts the ladder but cannot separate the two, and the ladder stays
the arbiter for v29 against v30. The Corp's gate at v3 is therefore partly met: v28's ordering against v29 and v30
holds, and v29 − v30 does not separate.

**The Corp's 3×3 planner at v3** (the 3,336 Corp roots, the heuristic's pruned choices labelled): live Standard
against the heuristic alone −0.0020 [−0.0040, 0.0002] over every root, −0.0090 [−0.0191, 0.0009] over the 735 roots
where they choose differently. The planner reads ahead, just short of separating, where v2 had it worse and the
core's held-out roots at v3 had it level (+0.0029 [−0.0049, 0.0110]); the ladder has it ahead (+36 to +97 Elo). Before
the pruned choices were labelled the gap read −0.0041 [−0.0062, −0.0019]: half of it was the heuristic's 190 pruned
choices valued on 8 samples.

**S1.5's confound note closes.** Every gate read on the Corp from here is on v3 labels: the core, and the S1.6 Corp
roots. The remaining v2 labels (the other targeted and finding roots) are relabelled when a comparison needs them, and
`score` refuses to mix them with v3.

## The heuristic track

### H1: the audit (9 October 2026)

The base rules of [STRATEGY_FUNDAMENTALS.md](STRATEGY_FUNDAMENTALS.md) (revision 2) against the live policies (Corp
v31, Runner v28), and the guide's mistakes counted as Oddity lints over saved games.

**The games.** The Runner v28 record's box ladder (`artifacts/r28/box-games`, 1,600 games, 400 deals): the Corp is
v31 (v30's behaviour) in every game, and the Runner is live v28 in 800 of them. No new run was needed.

```bash
ai-lint artifacts/r28/box-games --workers 3 --json --output lint.json
ai-runner-diagnosis artifacts/r28/box-games --workers 3
```

**The Runner's results by matchup** (live v28, 800 games, about 67 a cell):

| Corp | Magdalene | MuslihaT | Topan | All |
|---|---:|---:|---:|---:|
| LEO Glacier | 36% | 85% | 52% | 58% |
| Nebula Fast Advance | 32% | 38% | 41% | 37% |
| PT Untaian Shell Game | **3%** | **15%** | **6%** | **8%** |
| Zwicky Supermodernism | 21% | 61% | 18% | 33% |

`ai-runner-diagnosis`: the Runner wins 34%, loses 36% to agendas, 22% to a flatline the Corp deals and 8% to a flatline
of its own choosing (54 of the 62 by Measured Response's choice, taking the damage).

**The guide's mistakes as lints** (new in `OddityLints`, each named by its rule; per game of the side, live entrants):

| Lint | Rule | Per game | Games with one | Where |
|---|---|---:|---:|---|
| `runner-ends-turn-tagged` | R19 | 2.14 | 42% | 1,300 of 1,714 against Nebula |
| `runner-runs-on-thin-grip` | R18 | 2.08 | 45% | Against Untaian and Zwicky only (the damage decks), most from Topan |
| `remote-scored-uncontested` | R06 | 1.42 | 72% | Every matchup; least against Untaian and from MuslihaT |
| `runner-banks-credits` | R11 | 0.85 | 33% | |
| `draw-into-hq-flood` | C13 | 0.55 | 28% | |
| `agenda-stolen-from-remote` | C01, C02 | 0.47 | 34% | |
| `runner-flatlined` | R18 | 0.30 | 30% | 172 of 240 against Untaian: 56 to 60 of each Runner deck's 67 |
| `agenda-unprotected-at-turn-end` | C02 | 0.12 | 10% | |
| `decorative-remote-ice` | C08 | 0.08 | 6% | |
| `runner-credit-over-draw-early` | R12 | 0.05 | 2% | |
| `agenda-score-delayed` | C05 | 0 | 0% | |

The older lints are unchanged and low (the highest: `advanceable-ice-idle` 0.16, `central-open-remotes-grow` 0.11,
`archives-farmed` 0.10).

**What a credit is in the heuristic's units.** The guide prices in credits; the heuristic in points. A credit is
`HeuristicContext.CreditValue`: 140 below 3 credits, 110 below 8, 80 below 15, 45 from 15 (times `credit-scale`). A
draw is `DrawValue`: for the Runner 230 below 2 cards, 125 below 4, 70 below the hand size, 10 at it. So a guide
"credit" is about 110 points mid-game, and the guide's "about 0.5 to 1 credit" default preference is 50 to 110.

**The base rules against the code** (encoded, partly, missing, or contradicted):

| Rule | Status | Where, and what is missing |
|---|---|---|
| R01 run a fresh open central before optional rig | Partly | `RunnerValues.ServerV2`: a fresh R&D is about 340, a first breaker 730 (`BreakerCoverage`), so early installs win |
| R02 probe unknown ICE when the outcomes are tolerable | Encoded | `Run`'s unknown-ICE risk, scaled by the Corp's credits and the rig's coverage (v11) |
| R03 sequence a probe before the second target | Missing | One action at a time; the Runner's Standard does not plan |
| R04 no run into a known stop without payoff | Encoded | `run/known-unaffordable-or-lethal`, the repeated-run penalty, no aggression on a valueless run (v15) |
| R05 jack out when the run becomes worse | Partly | `Continue` jacks out only when unaffordable or lethal |
| R06 contest a likely scoring agenda | Partly | Advanced cards and v28's face-down remote card; the lint finds 1.42 uncontested remote scores a game |
| R07 HQ when the Corp has drawn without scoring | Encoded | `RunnerInference.HqAgendaShare` once the tracker knows half of HQ (v21) |
| R08 fresh R&D by default, never a known top again | Encoded | `CentralFreshness`, the tracker's known top; `rd-rerun-top-seen` is 0 |
| R09 Archives when it has new value | Encoded | `ServerV2`: known agendas and unseen face-down cards |
| R10 4+ credit central: prepare multi-access | Missing | The run's cost is charged, but nothing prefers waiting for multi-access |
| R11 fund a purpose, then spend | Partly | No reserve but a valuable root card's trash cost and a breaker saved for; the credit's value falls with the bank. 0.85 banking turns a game |
| R12 draw over a basic credit early | Contradicted in the values, rare in play | A draw is 70 with four cards against a credit's 110; the lint finds 0.05 a game |
| R13 burst economy before spending below its threshold | Missing | No ordering within a turn |
| R14 cheapest adequate answer, defer redundancy | Partly | Duplicate types 150, second copies refused; no payback rule for upgrades |
| R15 information before irreversible commitments | Partly | Draw before a run with one card or none (v25, v26) |
| R16 trash cheap early economy | Encoded | `TrashV13`: the income an asset will still make against the trash cost |
| R17 enablers before income | Partly | Approach-toll upgrades 430; no notion of an enabler |
| R18 grip cushion of D+1 against damage | Partly | Lethal checks are D > grip, so D cards are "safe"; damage costs a card a point. 0.30 flatlines a game, 2.08 thin-grip runs |
| R19 keep a click and 2 credits to clear a tag | Partly | `TagRisk` 180 a tag, resources exposed; no reserve. 2.14 tagged turn ends a game |
| R20 protect the irreplaceable breaker | Partly | Forced losses keep the most valuable card; nothing ahead of the encounter |
| R21 attack what a scoring commitment leaves open | Missing | |
| R22 desperation at the Corp's credible win | Partly | Match point on an advanced remote card at 4+ points (v15) |
| R23 leave harmless subroutines, accept cheap damage | Encoded | The whole-run model chooses what to break and what to let fire (A4a) |
| R24 graded mulligan | Contradicted | `Mulligan` keeps only economy plus a breaker or tutor, the gate the guide removes |
| C01 score before the Runner can contest | Encoded | `scoreableNow`, finishing 600, agenda waits for protection (v13, v21) |
| C02 budget defense and completion | Encoded | `ProtectionReserve`, the agenda's `ready` check. 0.47 remote steals and 0.12 unprotected agendas a game |
| C03 decline a rez that breaks the critical budget | Encoded | `rez/keep-credits-for-the-agenda-ice` (v13, v20) |
| C04 follow an expensive check with a scoring threat | Missing | |
| C05 score as soon as legal | Encoded | `agenda-score-delayed` is 0 |
| C06 stopping ICE where breaches matter | Encoded | `IcePlacementV11`: HQ holding agendas, central targets |
| C07 repeat taxes on the attacked central | Partly | ICE the rig cannot break +100; Archives by successful runs |
| C08 no second ICE on an idle remote | Encoded | Empty-remote ICE −100; `decorative-remote-ice` 0.08 |
| C09 ICE order by simulated approach | Missing | |
| C10 rez stopping ICE when the server matters | Encoded | `Rez`: end-the-run force, server value, denial, reserve |
| C11 save a limited defensive counter | Missing | Not modelled; no box card needs it |
| C12 burst economy early, engines with short payback | Partly | Asset installs fall with existing economy; no payback horizon |
| C13 stop optional draw at 3+ agendas in HQ | Missing | `DrawValue` reads only the hand's size. 0.55 flooded draws a game |
| C14 resolve an HQ flood in order | Partly | v23 and v30: an agenda leaves HQ only when HQ is no safer or most of it is agendas |
| C15 reassess central protection | Partly | Central ICE targets and score pressure |
| C16 keep a spare non-agenda for dilution | Partly | v30's dilution test |
| C17 break an R&D lock | Missing | |
| C18 two threats the Runner cannot both answer | Missing | |
| C19 exploit the Runner's observed habits | Missing | |
| C20 lethal first, then a score over incidental damage | Partly | Trap advancement and kill operations are valued; no lethal search |
| C21 shorten the game against a growing engine | Missing | |
| C22 the deck-out deadline | Encoded | Draws and rez draws refused at the deck's end |
| C23 mulligan for economy and affordable ICE | Partly | Economy (≤ 5) and ICE (rez ≤ 5); no 3+ agenda check |
| C24 bad publicity | Missing | Not modelled |

**The reading.** The Runner's losses concentrate where the guide is only partly encoded: survival against damage
(R18, Untaian at 8%), tags against Nebula (R19), and remote contests (R06, 72% of games). The base rules a new player
learns first are mostly there; what is missing is the margin (D+1, a tag reserve) and the matchup (a kill deck is
played differently). The Corp's gaps are fewer and smaller: flooded draws (C13) and remote steals (C02).

**The gap list for H3**, by count and consequence (the regret of the matching roots is not read yet; the core's
held-out roots carry no lint, so it waits for H3's own `diverge` roots):

1. **Survival against damage decks** (R18, with the shell-game and kill modules): the Runner wins 8% against Untaian,
   loses 172 games of 200 there to flatlines, and starts runs on two cards or fewer 2 times a game against the damage
   decks. A cushion of D+1, drawing up before runs on unknown cards against a deck that deals damage, and paying rather
   than taking Measured Response's damage when the grip is short.
2. **Tags against Nebula** (R19): 1,300 tagged turn ends in 200 games. Whether they cost games is the first question:
   Nebula rarely kills (32 flatlines in 200), so the reserve may matter less than the clicks the tags cost.
3. **Remote contests** (R06): 1.42 uncontested remote scores a game, in every matchup.
4. **The mulligan** (R24): contradicted outright; small in the box decks' openings, but cheap to replace.
5. **The Corp's HQ flood** (C13): 0.55 flooded draws a game.

### S5.1c: Corp Hard's play-out planner on the ladder (9 October 2026)

**Gate not met; search work stops (plan section 10.2).** `hard-playout` is Corp Hard whose turn actions take the
teacher's evaluation (`plan-playout 4`: lines of the turn with a one-turn screen, played on 4 turns past the root and
scored by the leaf, the live Standard opponent) at a beam of 4 and 4 samples; its Runner seat is Hard.

```bash
scripts/ai-ladder.sh --content gateway-elevation --entrants hard-playout,hard --deals 300 --batch-deals 48 --workers 12 \
  --verify-replays-every 8 --save-games artifacts/ai-ladder/s51c-box-games
```

1,200 games, no errors, none capped, about 2 h 40 min (the H1 lint runs shared the machine for part of it). Corp
`hard-playout` − `hard` = **+6 Elo [−32, 47]**, not separated (score 54% against 53%); the Runner seats are both Hard
and read 0. `--stop-when-clear` could not stop a ladder whose Runner seats are identical, so it ran the 300 deals two
hours buy, as the step allows.

**Reading.** S4.4's ranking gain (lines ordered about 81% right at 4 turns against about 60% at the turn's end) does not
turn into games won at the samples a decision can afford: the lines the planner tells apart are mostly close in value,
and the decisions where the order matters are too few to move the result. Corp Hard stays the 3×3 planner; `plan-playout`
and the entrant stay for the record. The decision cost was not profiled separately.

### H3 batch 1: Runner v29, a grip cushion against damage (9 October 2026)

**Not shipped: level on the ladder after three variants.** The default stays Runner v28; v29 stays constructible
(`standard-r29`) for the next attempt.

**The change (R18).** `Cushion` in `Run`: what a run risks against damage the run model does not know, with the grip
left after the known damage: unknown ICE whose subroutines would deal more than that grip (6000, as a flatline) or
exactly it (500), an ambush among HQ's and R&D's cards the Corp can pay for (Byte!; only remote roots were priced
before), and an operation that punishes the run's success (Measured Response) when the clicks left after the run
can't draw the grip up to survive it (the chance the Corp holds one, times 4000).

| Variant | Runner v29 − v28, box, 400 deals | Untaian | LEO | Nebula | Zwicky |
|---|---:|---:|---:|---:|---:|
| v28 (H1) | | 8% | 58% | 37% | 33% |
| a: as above | −18 [−48, +15] | 13% | 48% | 40% | 24% |
| b: each term only with evidence the Corp plays that kind of card (on its list, or seen) | −20 [−56, +12] | 12% | 46% | 41% | 25% |
| c: b, and unknown ICE only of types the rig can't break (R02) | **+2 [−30, +38]** | 15% | 57% | 36% | 29% |

(The cells are the Runner's win rate against each Corp, 200 games a Corp; the v28 row is the same games, which the
ladder repeats exactly.) Variant c's lints against v28 on its 1,600 games: flatlines 224 against 240, thin-grip runs
1.87 against 2.08 a game, banking turns 0.98 against 0.85, uncontested remote scores 1.53 against 1.42.

**Reading.** Survival is priced better and the Runner still loses the Untaian matchup: 15% is twice 8% and still the
worst cell by far, and the runs v29 declines are paid for elsewhere (fewer remote contests, more banked credits). Variant
a showed why a Standard Runner can't price this alone: its prior is the whole pool, so every Corp was priced as the one
that deals damage, and Topan, which pays meat damage for its installs, stopped running against LEO (52% to 24%).
What the matchup needs is the deck note (H2): against a shell game the Runner plays a different game, not the same
game with a margin. The next attempt starts from H2's Untaian note and variant c.

### H3 batch 2: Runner v30, the PT Untaian note (9 October 2026)

**Shipped: Runner v30 is the default.** The rules come from the user's matchup note
([MATCHUP_PT_UNTAIAN.md](MATCHUP_PT_UNTAIAN.md), the first H2 note) and build on v29 variant c:

- **PT08, R17 (engine removal).** A card whose own triggers damage the Runner, other than on access, is an engine:
  `RunnerValues.TrashV13` values it at 400 plus 150 a point of its largest damage. Phật Gioan Baotixita (1 to 3 net on
  the first agenda each turn) was worth less than its trash cost of 3, and the Runner never trashed it.
- **PT13, PT15 (steal damage).** `Cushion` adds the damage a non-winning steal deals (`RunnerInference.StealDamage`:
  the strongest choice the Corp's rezzed cards can make on an agenda scored or stolen, by the counters they hold; none
  once an agenda has changed hands this turn) at the chance the access finds an agenda (`AgendaChance`).
- **PT03, PT04 (recovery clicks).** Each card of damage the run is expected to deal beyond the clicks left after it
  costs 125, about a basic draw: dangerous runs move early in the turn.

H1's flatline breakdown had 50 deaths "accessing" an Untaian agenda that it could not attribute; the note named the
cause (Phật).

**An engine fix the ladder found.** The first 400-deal ladder had 2 errors, one deal (Magdalene against Untaian): a
Conduit run on R&D moved to Archives by Proprionegation kept Conduit's R&D access bonus and its R&D-only source, and the
engine rejected its own state. A moved run now keeps its installed source, a bonus its source declares only for the old
server does not follow it, and the engine's own run checks take the validator's Archives allowance; without it a moved
run counted as no real turn's run, and a steal there was judged by the fixtures' three-point win. Regression test
`AnInstalledSourcesRunMovedByProprionegationGoesOnWithoutItsOwnServersAccess` (fails before the fix); per-slice fuzz on
every pool (`--games-per-pairing 8 --verify-replays-every 8`): official 24, Gateway 288, Elevation 1,152,
Gateway–Elevation 288, NSG core sets 2,592 games, every one terminal, 543 replays verified.

**Ladders** (`standard-r30` against `standard`, then Runner v28; after the fix, no errors, none capped):

| Pool | Deals | Runner v30 − v28 |
|---|---:|---:|
| Core Battle Box | 800 | **+30 Elo [+9, +55]**, separated |
| Gateway | 240 | −3 [−42, +29], level |

The Corp seats are the same policy and read 0. Anchors: `standard` (Runner v30) − `standard-m5` on 240 box deals, Corp
+128 [68, 201], Runner +332 [273, 417].

| Runner's win rate, 800 deals | Magdalene | MuslihaT | Topan | All, v30 | All, v28 |
|---|---:|---:|---:|---:|---:|
| LEO Glacier | 35% | 82% | 52% | 56% | 57% |
| Nebula Fast Advance | 19% | 36% | 46% | 34% | 35% |
| PT Untaian Shell Game | 10% | 63% | 16% | **30%** | **11%** |
| Zwicky Supermodernism | 17% | 49% | 25% | 30% | 30% |

**How the Runner loses** (`ai-runner-diagnosis`, 1,600 games each): wins 33% to 38%; flatlines dealt by the Corp 21% to
11%, its own 9% to 11%, agendas 37% to 40%. Lints a game, v28 against v30: flatlined 0.30 to 0.22, thin-grip runs 4.09 to
3.92 (counted since #131's review with native ICE damage), banking turns 0.75 to 0.94, tagged turn ends 2.19 to 2.30,
uncontested remote scores 1.41 to 1.62.

**Regret** (bot-check, core held-out, teacher v3): Runner v30 0.0563 [0.0458, 0.0640] against v28's 0.0591. **Puzzles**:
28/29 box, 5/5 NSG core sets, as before.

**What is left.** Untaian is still the worst matchup for Magdalene and Topan (10% and 16%); MuslihaT's 63% shows what
the note's plan does when the deck can run early. The Runner now banks more and contests fewer remotes (R11, R06); the
next notes and batches start there. A new teacher: labels made from now on model Runner v30 and are named by their
versions (`RegretLabels.VersionOf`); the stored v2 and v3 labels keep their names.

**The review of #132.** Codex found that the steal-damage exemption at 5 points ignored one-point agendas (Greenmail takes
a Runner on 5 to 6, and Phật fires); it now holds only when the Corp's smallest possible agenda would win. The 800-deal
box ladder repeated after the fix (`standard` − `standard-r28`) reads the same, +30 [+9, +55], cell for cell.

### H3 batch 3: Runner v31, the Nebula note's tags (9 October 2026)

**Not shipped: level after two variants, and a third rule that hurt.** The default stays Runner v30; v31 stays
constructible (`standard-r31`, variant b below). The notes for the other three box Corps are committed with it:
[MATCHUP_ZWICKY.md](MATCHUP_ZWICKY.md), [MATCHUP_LEO.md](MATCHUP_LEO.md), [MATCHUP_NEBULA.md](MATCHUP_NEBULA.md).

**Why tags.** H1 counted about 6.5 tagged turn ends a game against Nebula, and the Runner wins 35% there. Before v31 a
tag was priced at a flat 180 (300 in a run), so removing one (2 credits, about 220) never paid unless a resource was at
risk: the bot never cleared tags against Nebula.

| Variant | Rule | Runner v31 − v30, box, 400 deals | Against Nebula |
|---|---|---:|---:|
| v30 | | | 35% |
| a | NE17 to NE22: a tag priced by what the Corp's next turn can take for it (`RunnerInference.TagThreat`: an option that reinstalls a scored agenda once the tags reach its points, IP Enforcement; one that takes credits, Bigger Picture, counted twice), with evidence the Corp plays such a card; a run's tags at the cheaper of keeping them and clearing what the turn can (NE25) | −2 [−39, +31] | 34% |
| b | a, and against a Corp that has shown tag-giving cards (Ping, Funhouse, Doomscroll) clearing a tag beats optional setup (NE17) | 0 [−35, +32] | 34% |
| c | b, and a successful HQ or R&D run that flips Gemilang Arena back is worth the click the face gives the Corp (NE04 to NE06, 330 a click) | −14 [−49, +21] | **26%** |

Variant a changed only the Nebula games (every other cell repeated v30's exactly): the evidence gate held, and the
punishers, one copy each, were rarely seen. Tagged turn ends against Nebula fell only from 1,278 to 1,226.

**Reading.** Against the bot Corp, tags do not decide the Nebula matchup: clearing them by default (b) moved nothing.
The Gemilang flip at 330 a click sent the Runner into central runs it overpaid for; the note's own figure ("a useful
HQ/R&D run costing roughly 2 to 4 credits") is a preference over optional setup, not a value added to every central run.
Variant c is removed from v31. What loses the Nebula games is fast advance from HQ: the next attempt reads the losses
(which agendas are scored from where, against what Runner pressure) before choosing a rule.

**The review of #133.** Codex found two gaps in v31's tag pricing, both fixed with tests: a known agenda's on-steal tag
(Tomorrow's Headline) now counts toward a run's tags, and every tag choice (Funhouse's take a tag or end the run, its
pay 4 or take a tag) prices the tag with the punishers' threat through `RunnerValues.TagRisk`. v31 is not the default,
and its ladders above were read before these fixes; the next attempt measures v31 as it now stands.

### H3 batch 4: Runner v32, advanced remote cards as agendas (10 October 2026)

**Shipped: Runner v32 is the default.** It is built on v30, not v31: v31's tag rules (batch 3, level) are v31's alone
(`HeuristicContext.TagGeneration`).

**The diagnosis.** `remote-scored-uncontested` now records what the Runner faced at its last turn before the score. Over
the 1,600 v30 games of batch 2's repeated ladder (2,584 such scores):

| At the Runner's last turn before the score | Share |
|---|---:|
| The agenda showed advancement counters (1: 46%, 2: 29%, 3 or more: 10%) | 85% |
| The Runner made no run at all that turn | 50% |
| The remote had a single unrezzed ICE | 32% |
| The Runner had 0 to 4 credits / 5 to 9 / 10 or more | 57% / 26% / 16% |

v30 valued an advanced face-down card in a remote at 190 and 200 a counter (390 at one), against 860 for a known
two-point agenda, though in three of the four box decks the only advanceable card in a remote is an agenda
(MATCHUP_ZWICKY.md ZW07).

**The change** (`RunnerValues.ServerV2`, `RunnerInference.AdvancedRootAgenda`; ZW05, LE15, R06). An advanced face-down
card in a remote is worth 190 plus the chance an advanced card is an agenda (the agendas' share of the root cards that
can be advanced: agendas, Urtica Cipher, Clearinghouse, by the tier's prior) times an agenda's worth over that, and
variant b counts the score the steal denies the Corp: half that worth again (`AdvancedDenial` 1.5).

| Variant | Box deals | Runner v32 − v30 |
|---|---:|---:|
| a: the agenda's worth | 400 | +14 [−21, +46] |
| a | 800 | +15 [−7, +39] |
| b: with the denied score | 800 | +24 [−1, +47] |
| b | 1,600 | **+23 [+6, +40]**, separated |
| b, Gateway | 240 | +16 [−27, +60], level |

The 1,600-deal ladder was decided on before it ran (ship if its interval cleared zero), after the 800-deal one missed by
one point; extending a ladder after a near miss raises the chance of a false gain somewhat, and the record says so. Its
first 800 deals are the 800-deal ladder's, so the two are not independent. No errors in any of them.

| Runner's win rate, 800 deals | Magdalene | MuslihaT | Topan | All, v32 | All, v30 |
|---|---:|---:|---:|---:|---:|
| LEO Glacier | 44% | 85% | 56% | **62%** | 56% |
| Nebula Fast Advance | 21% | 45% | 46% | 37% | 34% |
| PT Untaian Shell Game | 16% | 70% | 18% | 35% | 30% |
| Zwicky Supermodernism | 21% | 48% | 24% | 31% | 30% |

Lints a game, v30 against v32b on the 800-deal games: uncontested remote scores 1.62 to 1.39, banking turns 0.94 to 0.87,
flatlines 0.22 to 0.20.

Anchors (240 box deals): `standard` (Runner v32) − `standard-m5`, Corp +128 [66, 202], Runner +366 [304, 438]. Regret
(bot-check, core held-out, teacher v3): Runner v32 0.0576 [0.0479, 0.0653] against v30's 0.0563, level within its
interval; the suite's roots hold few advanced remotes for v32 to change. Puzzles: 28/29 box, 5/5 NSG core sets, as
before.

**The review of #134.** Codex found two gaps, both fixed with tests. v32's agenda chance ignored what the tracker believes of
the slot (a known Urtica half believed to be there still read at the pool's agenda share); it now takes the slot's
belief as it stands and the prior for the rest, as `RootAgenda` does. And the lint read the Runner's state as its turn
began, before its turn-begin income and the window where ICE may be rezzed; it now reads it at the Runner's first turn
action (the playtest fixture's Runner had 8 credits there, not 6; the diagnosis table above is re-read, and only the
credit split moved). After the fixes, the 1,600-deal box ladder (`standard` − `standard-r30`): Runner v32 **+19 [+2, +37]**
over v30, separated; no errors.

### H3 batch 5: Runner v33, the Nebula losses (10 October 2026)

**Not shipped: level at 1,600 deals.** The default stays Runner v32; v33 stays constructible (`standard-r33`, variant b).

**The diagnosis** (a throwaway replay of the ~400 games each Runner deck played as v32 against each Corp, batch 4's
800-deal ladder; not committed):

| Against | Runner's credits at its first action | Central runs a turn | HQ holds an agenda (turns) | Steals from HQ |
|---|---:|---:|---:|---:|
| Nebula | **4.1** | 0.49 | 80% | 250 |
| LEO | 6.1 | 0.58 | 78% | 364 |
| Zwicky | 6.0 | 0.50 | 82% | 284 |
| PT Untaian | 4.8 | 0.42 | 84% | 250 |

The bot Nebula mostly does not fast advance: 778 of its 1,140 scores came from agendas installed on an earlier turn.
Against Nebula the Runner spent, a game, 5.7 credits (and about 3 clicks) clearing tags against 0.4 against LEO, 4.3
trashing accessed cards against 2.9, and lost 1.6 to the Corp (Bigger Picture 1.0, Whitespace 0.6).

**The change** (v33, on v32): an asset holding credits is worth only the withdrawals after the Corp's next one
(`RunnerValues.TrashV13`; NE15: Regolith's last 3 deny nothing), and HQ is valued by `HqAgendaShare` (which carries the
pool's fitted HQ factor) however little of HQ the tracker knows (NE12); variant b withholds that from a Corp with access
ambushes or a live steal-damage engine (PT09).

| Variant | Deals | Runner v33 − v32 | Nebula, v33 against v32 |
|---|---:|---:|---:|
| a | 800 | +8 [−16, +30] | 45% against 37% |
| b | 800 | +9 [−13, +28] | 45% against 37% |
| b | 1,600 | **+1 [−17, +17]** | level in every Nebula pairing |

**Reading.** The 800-deal Nebula gain was noise: one cell (MuslihaT against Nebula, about 200 games) carried it, and the
1,600-deal ladder, which repeats those deals and adds as many, put every Nebula pairing level. A cell of a few hundred
games at 800 deals is not evidence on its own; only the ladder's interval decides.

**The review of #135.** Codex found that a campaign's payout when the Corp's turn begins (Nico Campaign, Anthill
Excavation Contract) was not read as its next withdrawal, so v33 still counted all its credits as deniable; it now is,
with a test. v33 is not the default, and its ladders above were read before this fix.

### H3 batch 6: the Corp side, Corp v32 (10 October 2026)

**Not shipped: worse.** The default stays Corp v31; v32 stays constructible (`standard-c32`) for the record.

**The diagnosis.** `agenda-stolen-from-remote` now records what protected the remote, how long the agenda sat there and
the ICE the Corp left unrezzed though it could pay for it. Over batch 5's 800-deal games (Corp v31 throughout, 1,083
remote steals in 1,600 Corp games):

| At the steal | Share |
|---|---:|
| One ICE on the remote, rezzed | 54% |
| Two ICE, both rezzed | 24% |
| No unrezzed ICE the Corp could have paid for | 95% |
| Stolen on the Runner's first turn after the install | 83% |
| The Corp had 10 credits or more as the run began | 43% |

Inspecting the installs (LEO Glacier on 16 credits putting Offworld Office behind one Flyswatter, with two agendas in a
three-card HQ) showed v31's flood clause at work: with two agendas or more in HQ, an agenda goes into a remote the Runner
can break whenever HQ is no safer and agendas are most of it.

**The change** (Corp v32; the guide's C14): an agenda that can't be scored this turn waits in HQ whenever the Runner
gets into its server next turn, unless HQ is full.

**The result**, box, 800 deals: Corp v31 − v32 = **+50 Elo [+29, +74]**, v32 worse. The loss is in Nebula (two of its
three pairings, about −0.27 a deal) and Zwicky (−0.11 and −0.16); LEO and PT Untaian are level.

**Reading.** The remote steals are the price of the Corp's scoring tempo, not a free mistake: an agenda held in HQ is
not scored, and the faster decks lose more by holding than the remote steals cost them. v23's flood clause, which let
agendas out, was right for this Corp bot. A better Corp rule here protects the scoring server rather than delays the
install (C01, C02: a second layer when the Corp is rich, as LEO was); that is the next attempt.

**The review of #136.** Codex found that an agenda a card's effect puts in a remote (Humanoid Resources, in the LEO and
Zwicky lists) was never tracked, so its steal had no residence time (the 3.5% of steals without one above); the lint now
tracks every agenda that reaches a remote's root, with a saved-game test (`agenda-installed-by-effect`).

### H3 batch 7: Corp v33, the scoring server protected first (11 October 2026)

**Not shipped: level once the review's fixes were in** (see the review below). The default stays Corp v31; v33 stays
constructible (`standard-c33`). It is built on Corp v31, not v32 (batch 6, worse).

**The change** (the guide's C01, C02; `CorpHeuristicPolicy.Install`). v31's flood clause still lets an agenda out of an
HQ holding two or more, but not into a server the Runner gets into next turn while HQ holds ICE the Corp can put there
and rez (`ProtectionInHand`); that agenda waits a turn, and the ICE on the empty remote the Runner gets into gains 300
(`ProtectionBonus`), so the protection it waits for goes in. Without such ICE, v31's tempo stands. Batch 6 had shown
that delaying the agenda alone (v32) loses 50 Elo; this delays it only when the layer can go in now.

| | Corp v33 − v31 |
|---|---:|
| Box, 800 deals | **+26 Elo [+5, +48]**, separated; 9 of the 12 Corp pairings lean v33's way |
| Gateway, 240 deals | +16 [−19, +54], level |
| Remote steals, 1,600 Corp games each | 1,268 to 1,082 (−15%) |
| Anchors (240 box deals, `standard` − `standard-m5`) | Corp +152 [52, 258], Runner +333 [233, 446] |
| Regret (bot-check, core held-out, teacher v3) | 0.0579 to 0.0569, level within the interval |
| Puzzles | 28/29 box, 5/5 NSG core sets, as before |

**Test:** `CorpCodexV20Tests.TheScoringServerIsProtectedBeforeTheAgendaGoesIn`, from a box ladder game (LEO Glacier
against Magdalene, action 722): v31 installs the agenda behind one ICE, v33 installs ICE.


**The review of #137.** Codex found four gaps, all valid:

- v33's affordability check read the ICE's printed rez cost, not what the cards in play add to it (Fransofia Ward's +1);
  it now counts them, with a test (`AnIceRezModifierInPlayCounts`).
- The agenda waited for any remote the Runner gets into, but the layer's bonus went only to an empty root, so a remote
  holding an upgrade (LEO's Manegarm, Mercia, Anoetic Void) got the delay without the layer; the bonus now covers every
  remote without an agenda in its root.
- A bot behaviour change needs the per-slice fuzz on every pool, and a new policy version the budget-scaling ladder
  (AGENTS.md); both had been skipped here and, before, for Runner v32 (batch 4). They now ran on the current defaults
  (Corp v33, Runner v32): the fuzz, `--games-per-pairing 8 --verify-replays-every 8`, every game terminal on every pool
  (official 24, Gateway 288, Elevation 1,152, Gateway–Elevation 288, NSG core sets 2,592; 543 replays verified); the
  budget-scaling ladder, `standard-x4` − `standard-x1` on 240 box deals, Corp −11 [−49, +31], Runner +21 [−21, +65], flat
  as in S0.3.

With the fixes, Corp v33 − v31 on the box: **+11 [−10, +37]** at 800 deals, and **+16 [−2, +30]** at 1,600 (the rule,
decided before the run, was to keep v33 the default only if that interval cleared zero). It did not, so the default went
back to Corp v31. The measured gain was the pre-fix v33's (+26 [+5, +48] at 800), and that version carried the
upgrade-remote bug; it is not shipped knowingly. The direction holds (remote steals fell 15%), and the next attempt
starts from the fixed v33.

### H3 batch 8: Corp v34, v33 and no optional draw into a flooded HQ (11 October 2026)

**Shipped: Corp v34 is the default.** It is the fixed v33 (batch 7, the scoring server protected first) with the guide's
C13: with three or more agendas in HQ, the Corp doesn't click to draw (`FloodedDraw` takes the draw's value and a
credit's off it, so the heuristic ranks the draw below a credit). Card effects that draw are unchanged.

| | Corp v34 − v31 |
|---|---:|
| Box, 1,600 deals | **+18 Elo [+0.2, +33]**; Corp wins 59% to 62%; 8 of the 12 Corp pairings lean v34's way |
| Gateway, 240 deals | 0 [−39, +43], level (no harm) |
| Basic draws with 3+ agendas in HQ, 3,200 Corp games each | 1,856 to 458 (−75%) |
| Remote steals, 3,200 Corp games each | 2,572 to 2,288 (−11%) |
| Anchors (240 box deals, `standard` − `standard-m5`) | Corp +152 [38, 249], Runner +333 [231, 444] |
| Regret (bot-check, core held-out, teacher v3) | 0.0579 to 0.0568 [0.0456, 0.0711], level within the interval |
| Puzzles | 28/29 box, 5/5 NSG core sets, as before |

The rule, decided before the run, was to ship v34 only if the 1,600-deal interval cleared zero. It does, narrowly; the
ladder's `separated=false` is its expected order (v34 below v31), not the interval. Most of the gain is likely v33's
(+16 [−2, +30] alone); the flood rule adds a few points on top. The 458 flooded draws left are the turn planner's:
it plays out the heuristic's top candidates and can pick the draw over its ranking. Gating the planner's draws too is
the obvious next step.

**Test:** `CorpCodexV20Tests.AFloodedHqDrawsNoMoreCards`, from a box ladder game (LEO Glacier against Magdalene, action
55, turn 2): v31 draws with three agendas in HQ, v34 doesn't.

**Verification.** The per-slice fuzz, `--games-per-pairing 8 --verify-replays-every 8`, every game terminal on every
pool (official 24, Gateway 288, Elevation 1,152, Gateway–Elevation 288, NSG core sets 2,592; 543 replays verified). The
budget-scaling ladder, `standard-x4` − `standard-x1` on 240 box deals: Corp −20 [−53, +21], Runner +15 [−19, +61], flat as
in S0.3 and batch 7.

**The review of #138.** Codex found one gap, valid: the flood threshold was three agendas whatever the HQ's size, where
the guide's C13 says hand-size modifiers change it. A larger HQ (Precision Design, Superconducting Hub) now raises it by
its extra size, with a test (`TheFloodedDrawThresholdFollowsTheHqSize`). Only the NSG core-sets decks hold those cards,
so the box and Gateway ladders above are unchanged; the NSG core-sets fuzz ran again on the fix.

### H3 batch 9: Corp v35, the planner's flooded draws (11 October 2026)

**Not shipped: level.** The default stays Corp v34; v35 stays constructible (`standard-c35`).

**The change.** v34 still drew into a flooded HQ 458 times in 3,200 box games. At those decisions the heuristic ranked
the draw below a credit (−45 against +45 at both probed decisions), but the turn planner's rollouts, whose end-of-turn evaluation values a card
in HQ and can't see the flood, lifted it about 120 points above the credit. v35 puts the flooded draw a priority band
below every other choice (`economy/no-draw-into-flooded-hq`), so the planner can no longer prefer it; it stays the choice
of last resort, and a draw from a near-empty R&D keeps its own guard.

| | Corp v35 − v34 |
|---|---:|
| Box, 1,600 deals | **+3 Elo [−11, +20]**, level; Corp wins 62% each |
| Basic draws with 3+ agendas in HQ, 3,200 Corp games each | 532 to 102 (−81%) |
| Remote steals, 3,200 Corp games each | 2,282 to 2,264, level |

The rule, decided before the run, was to ship v35 only if the interval cleared zero; it did not. The planner's extra
draws weren't costing games measurably; at both decisions probed the Corp was rich (a credit worth only 45), where a
card in HQ is about as good as a credit.

**Test:** `CorpCodexV20Tests.ThePlannerDrawsNoMoreCardsIntoAFloodedHq`, from a box ladder game (LEO Glacier against
Muslihat, actions 103 and 182): v34's planner draws with three agendas in HQ, v35 doesn't.

**Lint (C23).** `corp-keeps-flooded-opening`, the Corp keeping a first hand with three agendas or more: 16 in 3,200 box
games (0.5%), too rare for a policy change to show on a ladder, so the guide's C23 stays unencoded.

### H3 batch 10: Runner v34, the first Measured Response (12 October 2026)

**Not shipped: level.** The default stays Runner v32; v34 stays constructible (`standard-r34`).

**The diagnosis.** `ai-runner-diagnosis` put 7% of the Runner's games (234 of 3,200, v32 on the box) down to a flatline
to Measured Response (4 meat damage unless the Runner pays 8, at threat 4). A replay of all 468 (both seats' Runners):

| How the threat reached 4 | Deaths | Measured Response seen before |
|---|---:|---:|
| Already at 4 when the Runner's turn began | 292 | 24 |
| The Runner's own steal that turn (PT16) | 132 | 14 |
| The Corp scored to 4 before playing it | 44 | 0 |

In 430 of them (92%) it was the first copy the Runner met, and v26's grip guard (`Cushion`, the end-of-turn draw) only
wakes on evidence: the list (Hard) or a seen copy. Zwicky (Weyland) dealt 264 of the deaths, PT Untaian (Jinteki,
splashing two) 204; at death the Runner held 3 cards or fewer with under 8 credits in all but a few.

**The change** (MATCHUP_PT_UNTAIAN.md PT05, PT16, PT17):

- The evaluation catalog answers each card's printed faction (`FactionOf`, outside its fingerprint), public like its cost. A punishing operation in the Corp
  identity's faction is evidence, as likely as a seen copy (Zwicky's).
- A Corp that has shown three different damage-dealing cards is a damage deck, evidence too (Untaian has ten such cards;
  LEO two, Nebula one).
- After a successful run, a card played or installed from the grip that leaves it, with the clicks left to draw, below
  what the operation needs pays for the risk (v26 only rewarded the draw: a Zwicky game drew to four, then played
  Creative Commission, which also loses the last click).
- A run whose steal would raise the threat level to arm the operation pays for it, weighted by the steal's chance.

| | Runner v34 − v32 |
|---|---:|
| Box, 1,600 deals | **+6 Elo [−11, +24]**, level; Runner wins 38% to 39% |
| Flatlines to Measured Response, 3,200 Runner games each | 232 to 168 (−28%) |
| Losses to agendas | 42% to 44% |
| Untaian / Zwicky win rate, 800 games each | 30.0% to 32.2% / 29.8% to 31.1% |

The rule, decided before the run, was to ship v34 only if the interval cleared zero; it did not. The deaths it saved
mostly became agenda losses: at threat 4 the Corp is usually a score from winning, so the flatline was how a lost game
ended, not why. The damage-deck evidence also comes late against Untaian, whose early deaths (turns 2 to 4) precede
three damage cards.

**Tests:** `RunnerPunisherV34Tests.TheGripStaysAboveMeasuredResponseInAWeylandGame` (a box ladder game, Zwicky against
Magdalene, action 379: v32 plays Creative Commission and dies, v34 doesn't); `ACardOfTheCorpIdentitysFactionIsInFaction`;
`ThreeDamageCardsSeenMakeADamageDeck`.

**The review of #139.** Codex found one gap, valid: the grip floor priced every played card as one card fewer, so a draw
event (VRcation's four, Ritual) that refills the grip could be refused as a card spent. It now counts what a played card
draws as well as the clicks it loses, with a test (`TheGripFloorCountsAPlayedCardsDrawsAndLostClicks`). v34 isn't the
default, so its ladder wasn't run again.

### H3 batch 11: Runner v35, Madani's hosting (12 October 2026)

**Shipped: Runner v35 is the default.** It is v32 (not v33 or v34, both level) with one change.

**The diagnosis.** Magdalene won 23% of her box games where MuslihaT won 60%. Her rig was no slower (2.0 programs and
hardware at her third turn, MuslihaT 1.7) and she ran as often, but a replay of 532 of her games counted 4,062 clicks on
Madani's hosting (7.6 a game, about a sixth of her clicks) against 554 installs from it (one a game). Madani hosts
programs from the grip face up, not installed, and installs one a turn for no click; hosting one program and installing
it later takes the same click as installing it, and only hosting two or more at once saves any. v32 valued every hosting
at 280 (a card choice's 180 and hosting's 100), above most draws and credits, so the breakers the matchup notes ask
Magdalene to install early ("accelerate the minimum usable rig") sat on Madani.

**The change** (`RunnerHeuristicPolicy.Ability`): hosting on a console whose hosted cards don't play from the grip
(Madani; Bling's do) is worth 100 for each program in the grip past the first.

| | Runner v35 − v32 |
|---|---:|
| Box, 1,600 deals | **+27 Elo [+10, +43]**, separated; Runner wins 38% to 42% |
| Magdalene / MuslihaT / Topan, 1,066 games each | 23.6% to **35.6%** / 59.7% / 30.5%, the last two game for game |
| Gateway, 240 deals | 0 [−38, +39], level (no harm; no Gateway Runner holds Madani) |
| Anchors (240 box deals, `standard` − `standard-m5`) | Corp +138 [69, 212], Runner +416 [356, 491] |
| Regret (bot-check, core held-out, teacher v3) | Runner 0.0576 [0.0479, 0.0653], as v32's |
| Puzzles | 28/29 box, 5/5 NSG core sets, as before |

The rule, decided before the run, was to ship v35 only if the interval cleared zero; it did.

**Test:** `RunnerMadaniV35Tests.OneProgramIsNotHostedOnMadani`, from a box ladder game (LEO Glacier against Magdalene,
action 273, one program in the grip): v32 hosts it, v35 doesn't.

**Verification.** The per-slice fuzz, `--games-per-pairing 8 --verify-replays-every 8`, every game terminal on every
pool (official 24, Gateway 288, Elevation 1,152, Gateway–Elevation 288, NSG core sets 2,592; 543 replays verified). The
budget-scaling ladder, `standard-x4` − `standard-x1` on 240 box deals: Corp −19 [−55, +24], Runner +11 [−33, +52], flat as
before. `bot-check`'s first run timed out two coordinator tests (`FullMatchTests`, `BeatPlannerTests`, human Runner) under
its parallel suites; alone they pass twice (0.1 s and 8 s), and the gates run them again.

### H3 batch 12: Corp v36, fast advance with Nanomanagement (12 October 2026)

**The diagnosis.** A replay of the Corp's clicks per deck (6,400 box games, Runner v35) found Nebula, whose deck is built
to score "straight from hand with Nanomanagement and the flipped identity's extra clicks", never playing Nanomanagement
in 800 games: v34 priced it at its two clicks (200) less its 4 credits, always below zero. Corp wins by deck: LEO 40%,
Nebula 64%, PT Untaian and Zwicky 68%.

**The change** (MATCHUP_NEBULA.md NE07 to NE09; `CorpHeuristicPolicy.FastAdvance`): an operation that gains clicks is
worth 200 and 300 a point for the best agenda it lets the Corp score this turn that it couldn't score without it: one
from HQ, installed and advanced in full, or an installed one advanced the rest of the way, each advancement a click and
a credit. The identity's face isn't in the bot's view, so the flipped Nebula's refunded click isn't counted (the note's
front-side line: Nanomanagement on 7 credits installs and scores a three-advancement agenda).

| | Corp v36 − v34 |
|---|---:|
| Box, 1,600 deals (seed 1) | **+10 Elo [−4, +28]**, level; Corp wins 58% to 60% |
| Nebula, 804 games | 62.4% to 68.7%; the other three Corps game for game (none holds Nanomanagement) |
| Nebula's pairings | Magdalene +0.09 [+0.01, +0.18], MuslihaT +0.10 [+0.04, +0.16], Topan +0.00 [−0.07, +0.08] |

The rule, decided before the run, was to ship v36 only if the interval cleared zero; it did not. The change touches a
quarter of the box's games, so the whole-box interval dilutes it, and single-deck cells have misled before (batch 5).
**Declared before running it:** a confirmation on 3,200 fresh box deals (seed 2); v36 ships only if that interval clears
zero.

**Test:** `NanomanagementIsWorthTheAgendaItLetsTheCorpScore` (3 clicks and 7 credits score a three-advancement agenda; 6
credits don't; a two-advancement agenda scores without it).

**The confirmation (seed 2, 3,200 box deals): +8 Elo [−2, +20]**, level, so v36 is not shipped and the default stays Corp
v34. The Nebula effect repeated, 62.2% to 67.2% over 1,602 Nebula games, and the other Corps again played game for game;
a whole-box ladder can't resolve a gain confined to a quarter of its games at this size. Shipping it on the deck-level
evidence would need a rule decided before a run that measures that deck, which the ladder can't select today.

**The review of #141.** Codex found one gap, valid: the bonus counted only the operation being played, so NE09's chain
(front-side Nebula on 17 credits, three Nanomanagements, Next Big Thing) never started. The other click-gaining operations
in HQ now count, cheapest first and as far as the credits go, with a test (`ChainedNanomanagementsCountTowardTheScore`).
v36 isn't the default, so its ladders weren't run again.

### H3 batch 13: Runner v36, a draw engine over the turns left (12 October 2026)

**Not shipped: level.** The default stays Runner v35; v36 stays constructible (`standard-r36`).

**The diagnosis.** A replay of the actions each side was offered and took, per deck (1,600 box games), looked first at
LEO Glacier, the weakest Corp (36% to 40%). Its upgrades looked idle (Manegarm Skunkworks offered a rez 36 times a game,
rezzed 0.4) but weren't: in the window that matters, the Runner past all ICE on the upgrade's own server, LEO rezzed
Manegarm Skunkworks 0.37 of 0.5 times a game and Anoetic Void 0.37 of 0.4; the other offers were windows where a rez does
nothing. Topan (30%) left Verbal Plasticity in the grip: offered 4.3 installs a game, taken 0.38, from three copies, while
it took a basic draw nearly every turn. v6 valued its extra card on the first basic draw at three turns' worth, less
than a basic draw.

**The change** (`RunnerHeuristicPolicy.Install`): a better basic draw is worth its extra card over the turns the game
likely has left (13 less the turn, two to ten) at eight basic draws in ten turns.

| | Runner v36 − v35 |
|---|---:|
| Box, 1,600 deals | **−1 Elo [−18, +16]**, level |
| Magdalene / MuslihaT / Topan | 35.6% to 36.2% / 59.7% game for game / 30.5% to 29.4% |

The rule, decided before the run, was to ship v36 only if the interval cleared zero; it did not. Where v35 passed Verbal
Plasticity over early, v36 installed it at 7 of 40 such decisions, and the cards it drew didn't change Topan's games.

**Test:** `RunnerDrawEngineV36Tests.VerbalPlasticityIsInstalledEarly` (a box ladder game, LEO Glacier against Topan,
action 80 on turn 2: v35 passes it over, v36 installs it).

**The review of #142.** Codex asked for the per-slice fuzz and the budget-scaling ladder (AGENTS.md). Both play the
default policies (the fuzz's agents, `standard-x1` and `standard-x4`), which a version that isn't shipped leaves
unchanged, so they would exercise none of v36's code; they run when a version becomes the default, as they did for
Runner v35 (batch 11). The same holds for the other versions left constructible (Corp v35 and v36, Runner v33 and v34).

## Paired ladder intervals (12 October 2026)

**The finding.** Reading chiriboga's seeded gates (`docs/CHIRIBOGA_NOTES.md`), which judge a change by the paired
difference over the same seeds, showed that `RatingLadder.Rate` resampled single games in its bootstrap. A candidate
and its baseline play the same deal, so the deal's luck cancels in their gap only if a draw keeps their games together;
resampled one game at a time, the gap's interval carried every game's luck. The bootstrap now resamples deals, and a
two-entrant ladder prints a `paired` line per seat: the mean seat-score difference over deals, its interval, and how
many deals the candidate changed at all (chiriboga's "changed by the option" check). A change that touches few deals is
judged by them without dilution: the unchanged deals add nothing to the difference or to its noise.

The same ladder results, rescored (a re-reading, not a ship decision; each was decided by the rule declared for it):

| Ladder (1,600 box deals unless noted) | Interval as reported | Rescored by deal | Deals whose result changed |
|---|---:|---:|---:|
| Corp v36 − v34, 3,200 deals (seed 2) | +8 [−2, +20] | +8 [+3, +14] | 170 |
| Corp v36 − v34 (seed 1) | +10 [−4, +28] | +10 [+3, +18] | 77 |
| Corp v35 − v34 | +3 [−11, +20] | +3 [−3, +8] | 39 |
| Corp v34 − v31 | +18 [+0.2, +33] | +18 [+1, +35] | 401 |
| Corp v33 − v31 | +16 [−2, +30] | +16 [−1, +32] | 386 |
| Runner v35 − v32 | +27 [+10, +43] | +27 [+20, +34] | 80 |
| Runner v34 − v32 | +6 [−11, +24] | +6 [−1, +14] | 66 |
| Runner v36 − v35 | −1 [−18, +16] | −1 [−9, +7] | 133 |
| Runner v33 − v32 | +1 [−17, +17] | +1 [−17, +20] | 534 |

The narrower the change, the more the pairing gains: a Nebula-only change (77 to 170 deals) narrowed threefold, one that
moved 400 deals hardly at all. When both entrants of a seat are the same policy (a Corp ladder's two Runners), their
games are identical, which the per-deal mean handles.

**Re-tests, declared before running them.** Fresh seeds (seed 3), 1,600 box deals each, judged by the corrected
interval; a version becomes the default only if that interval clears zero:

- Corp v36 (fast advance with Nanomanagement) against Corp v34;
- Corp v35 (the planner's flooded draws) against Corp v34;
- Runner v37, new: v35 with v34's rules against the first Measured Response (its evidence from the Corp's faction or a
  damage deck, the grip floor, a steal that arms it), against Runner v35. v36's draw-engine rule is now v36's alone.

If both Corp versions pass, they are combined and the combination is measured against the better one before it ships.

**The re-tests (seed 3, 1,600 box deals each), judged by the rule declared above:**

| Candidate | Deal-paired interval | Paired score difference | Deals whose result changed | Outcome |
|---|---:|---:|---:|---|
| Corp v36 − v34 | +5 Elo [−2, +14] | +0.0075 [−0.0025, +0.0207] | 88 | not shipped |
| Corp v35 − v34 | +2 [−3, +8] | +0.0038 [−0.0038, +0.0125] | 48 | not shipped |
| **Runner v37 − v35** | **+8 [+1, +15]** | +0.0125 [+0.0019, +0.0231] | 94 | **shipped: Runner v37 is the default** |

Corp v36's gain was smaller on these seeds than on the first two, and its interval admits zero, so the default stays
Corp v34. Rescored by deal, its first two runs cleared zero; this one, the run declared under the corrected rule, does
not. Runner v37 (v34's rules against the first Measured Response, on top of v35) clears it; its
shipping checks follow.

**Runner v37's shipping checks.** Gateway, 240 deals: no deal changed (no Gateway Corp holds a punishing operation), so
no harm. The per-slice fuzz, `--games-per-pairing 8 --verify-replays-every 8`: every game terminal on every pool
(official 24, Gateway 288, Elevation 1,152, Gateway–Elevation 288, NSG core sets 2,592; 543 replays verified). The
budget-scaling ladder, `standard-x4` − `standard-x1` on 240 box deals: Corp −23 [−54, +10], Runner +10 [−29, +56], flat.
Anchors (`standard` − `standard-m5`, stopped clear at 48 deals): Corp +191 [105, 277], Runner +380 [309, 478].
`BOT_CHECK_SUITES=1 make bot-check`: every suite passes; regret Runner v37 0.0576, as v35; puzzles 28/29 box, 5/5 NSG core
sets.

**The review of #143.** Codex found one gap, valid: the count of changed deals came from each deal's averaged
difference, so changes against two opponents that cancel, or a different game with the same result, counted as
unchanged. Both counts now come game by game, before averaging: `changed` (a matched game's final state differs) and
`results-changed` (its result differs), with a test (`ChangedDealsAreCountedGameByGame`). The counts above are of deals
whose result changed; in those ladders both opponents were one policy, so nothing cancelled.

### Step 3 of the chiriboga notes: Corp v37, drawing out of a flooded HQ for ICE (12 October 2026)

**The diagnosis.** The chiriboga notes proposed judging a server's security by the Runner's real capability; our Corp
already does (`RunnerGetsIn`, the run model with the Runner's credits, three clicks of credit, burst and a shared rez
budget). So the question became why the Corp still lets agendas be stolen from remotes. A replay of 400 box deals
(Corp v34 against Runner v37) found the install behind each of 323 agenda steals from remotes. In the 268 that fall in
the twenty commonest situations:

| At the agenda's install | Steals |
|---|---:|
| HQ held 2 or more agendas | 85% |
| No ICE in HQ | 76% |
| Both: a flooded HQ and no ICE to protect a remote with | **74%** |
| The server had one ICE | 57% |

With nothing to protect an agenda with, the flooded Corp installs it where the Runner gets in; and v34 (C13) stopped
it drawing, so it couldn't find ICE either. The guide's C13 names the exception ("draw to seek a specific flood solution
when that is the best escape"), and chiriboga's emergency protection draws for protection when HQ is breachable and
holds none.

**The change.** Corp v37 is v34 with the flooded-draw stop applied only while HQ holds ICE.

**Declared before running it:** 1,600 fresh box deals (seed 4) against Corp v34, judged by the deal-paired interval;
v37 becomes the default only if that interval clears zero.

**Test:** `AFloodedHqDrawsForIceWhenItHoldsNone`.

**Result (seed 4, 1,600 box deals): +1 Elo [−6, +9], level**, paired score +0.0013 [−0.0094, +0.0131], 265 deals changed
and 82 results; v37 is not shipped and the default stays Corp v34. Drawing out of the flood for ICE finds protection
about as often as it finds more agendas: it changes many games and wins none on balance. So the draw stop isn't what
leaves those agendas exposed; what to do with a flooded, ICE-less HQ stays open.

## Versions never shipped, removed (12 October 2026)

After chiriboga's rule that a failed idea's code goes and its record stays (`docs/CHIRIBOGA_NOTES.md`), the versions that
were measured and never became the default were removed: Corp v32, v33, v35, v36 and v37; Runner v29, v31, v33, v34 and
v36, with their ladder entrants (`standard-c32`, `-c33`, `-c35` to `-c37`, `standard-r29`, `-r31`, `-r33`, `-r34`,
`-r36`), the rules only they used, and the tests that existed only for them. Their records above stay, and so do the rules
later versions carry: v33's in Corp v34, v29's grip cushion in every later Runner, and v34's rules against the first
Measured Response in Runner v37. The live versions are Corp v31 and v34, and Runner v27, v28, v30, v32, v35 and v37.

Gone with them: Runner v31's tag pricing (`TagThreat`, `TagDeck`, `StealTags`), v33's Nebula rules (HQ pressure,
hosted-credit trash value), v36's draw-engine horizon, Corp v32's held agendas, v35's flooded-draw priority band, v36's
fast advance (`FastAdvance`) and v37's flood exception. Corp v36's fast advance is the one with a deck-level effect
worth another look (Nebula 62% to 67-69% in three runs); its code is in git at `1f8e4f6`.

**Checked:** a 24-deal ladder of the live versions (Corp v34 and v31, Runner v37 and v35, seed 9) played before and
after the removal: all 216 games end in the same final state.

## Steps 3 and 4 of the next-steps list (13 October 2026)

### Step 3: a flooded HQ with no ICE is not the mistake

A replay of 400 box deals (Corp v34 against Runner v37, seed 5) followed every agenda the Corp installed to its end:

| At the install | Installs | Stolen | Scored |
|---|---:|---:|---:|
| HQ flooded, no ICE in HQ, one ICE on the remote | 286 | 31% | 66% |
| HQ flooded, no ICE in HQ, two ICE | 118 | 27% | 67% |
| HQ flooded, ICE in HQ, two ICE | 140 | 20% | 75% |
| HQ not flooded, ICE in HQ, two ICE | 137 | 13% | 82% |

Two installs in three from a flooded, ICE-less HQ are scored, so the install is the Corp's best line there and the
steals are its price (batch 6's finding, and why holding the agendas, v32, and drawing for ICE, v37, both failed). A
stronger remote was free in only about 40 of more than 1,300 installs, so ICE spread across remotes isn't the cause either. No
rule is made.

### Step 4: LEO's identity, Corp v38

LEO Glacier won 30% as the Corp, the Runner stealing 1.72 agendas a game from it (the other Corps 1.17 to 1.43). Its
identity ends a run by trashing a rezzed bioroid in the attacked server, once a turn. Of the 85 agendas stolen from
LEO's remotes, it could fire in none: 51 remotes had no bioroid, 17 only unrezzed ones, and in the other 17 LEO had
spent the ability on an earlier run that turn (the guide's C11). Of its 187 uses in 99 games, 71 were on a remote
holding an agenda, 22 on a remote without one.

**The change.** Corp v38 is v34 with three rules read from the identity's declared condition (a subtype rezzed in the
attacked server), not from its name: ICE of that subtype gains 250 on a remote an agenda is in or waits for, with none
there yet; rezzing it on an agenda's server gains 250; and the once-a-turn ending ability loses 500 against a server
with nothing at stake (a remote without an agenda, HQ without one, Archives) while another remote holds an agenda. A
96-deal trial's `ai-ladder-diff` showed the change it was made for: Bumi 1.0 and Brân 1.0 on remotes where v34 put N-Pot,
Flyswatter or Tithe.

**Declared before running it:** 1,600 fresh box deals (seed 7) against Corp v34, judged by the deal-paired interval; v38
becomes the default only if that interval clears zero.

**Test:** `CorpCodexV20Tests.LeosRemoteIsProtectedByABioroid` (LEO Glacier against MuslihaT, action 175: v34 installs
N-Pot on the remote, v38 Bumi 1.0).

### Step 4: Topan's empty grip, Runner v38

Topan won 31% of its box games, started its turns on 3.3 credits (MuslihaT 6.4), ran on a grip of two or fewer 5.5 to
7.3 times a game (MuslihaT about 2), and lost 22% of its games to flatlines. Its identity installs (5.6 a game, 750 in
134 games) took one card and dealt one meat damage; about a third of them left the grip empty, many with no click left
to draw. The Untaian note's Topan knob: skip the discount if it creates a lethal window.

**The change.** Runner v38 is v37 with the Runner's own damage priced by the grip it leaves: a turn action whose damage
empties the grip costs 300 more, and 400 more again with no click left to draw back. At 30 such last-click installs from
a two-card grip, v38 chose otherwise every time (a draw, a run, an event or another install).

**Declared before running it:** 1,600 fresh box deals (seed 8) against Runner v37, judged by the deal-paired interval;
v38 becomes the default only if that interval clears zero.

**Test:** `RunnerPunisherV34Tests.TopanKeepsACardAtTheTurnsEnd` (LEO Glacier against Topan, action 476: v37 empties its
grip on its last click, v38 doesn't).

### Steps 3 and 4: results

| Candidate (1,600 fresh box deals) | Deal-paired interval | Paired score difference | Deals changed / results changed | Outcome |
|---|---:|---:|---:|---|
| Corp v38 − v34 (seed 7) | −4 Elo [−9, +2] | −0.0063 [−0.0144, +0.0025] | 227 / 48 | not shipped |
| Runner v38 − v37 (seed 8) | +5 Elo [−5, +15] | +0.0069 [−0.0063, +0.0206] | 492 / 153 | not shipped |

Neither interval clears zero; the defaults stay Corp v34 and Runner v37, and both versions stay constructible
(`standard-c38`, `standard-r38`) for now. LEO's own Corp games went 37.1% to 34.6% (the other Corps game for game), Topan's
Runner games 31.3% to 33.3% (the other Runners game for game).

`ai-ladder-diff` on Corp v38's games: 227 of 1,600 deals departed, 19 results better and 29 worse, with no one kind of
change behind the loss. The commonest are the rule working as made (Brân 1.0 or Bumi 1.0 on the agenda's remote instead
of HQ or a new remote), which leaves HQ a layer short, and installs of a bioroid where v34 took a credit. Keeping LEO's
identity live on the remote costs about what it saves there.

## The misplay sweep (13 October 2026)

`ai-offers <games-dir> [--entrant E]` replays saved ladder games and lists, for each seat's deck, every kind of play it
was offered (a card's install, play, rez, advance or ability, a run, a basic action) with how often it was offered and
taken. Batch 11 found Madani's hosting this way by hand; the sweep does it for every card. It ran over the default bots
(Corp v34, Runner v37) playing themselves: 800 box deals (seed 21), 400 Elevation deals and 400 NSG core-set deals
(seed 22).

**The box:** no new misplay. What it flags is known (Nebula's Nanomanagement, Corp v36) or right: Urtica Cipher and Byte!
work face down and are never rezzed; Topan installs its hardware through its identity, not by clicks; Manegarm
Skunkworks is rezzed during runs (98 rezzes in 88 of its 134 games), not in the turn's windows. A card's offers have to be
read across all its timing windows.

**Elevation and the NSG core sets:** advanceable assets the Corp installs and never works.

| Card | Decks | Installed | Advanced | Rezzed |
|---|---|---:|---:|---:|
| Idiosyncresis (each counter: 3 credits, the Runner loses 2, when the Corp's turn begins) | Nebula, PT Untaian, Synapse; NBN, Weyland | about once a game | 1 in about 200 games | never |
| Plutus (rezzed by forfeiting an agenda or trashing 3 cards from HQ) | BANGUN, Nebula, Zwicky | about once a game | | never |

On the Runner's side, Conduit is rarely installed by a click (Magdalene on the box in 0 of 94 games it was offered) and
Shred never played; neither is as clear.

### Corp v39: Idiosyncresis advanced and rezzed

Corp v34 sees only damage grow with counters (`ScalesWithCounters`, the advanceable traps), so an advance of Idiosyncresis
was `advance/nonagenda-opportunity` (−20) and its rez `rez/no-current-payoff` (−10).

**The change.** Corp v39 is v34 with an advanceable asset that pays by its counters when the Corp's turn begins valued for
that payout: each counter (3 credits to the Corp, 2 lost by the Runner) is worth half its payout, for the Runner
trashing or accessing it first, less the credit it costs, up to four counters and keeping the ICE budget; with counters on
it, it is rezzed in the last windows before the Corp's turn, as a turn-income asset is. A 96-deal Elevation trial (seed
23) showed the cycle working (advanced, rezzed before the turn, cashed in) in 17 changed deals, −0.04 [−0.08, 0].

**Declared before running it:** 800 fresh Elevation deals (seed 24) against Corp v34, judged by the deal-paired
interval; v39 becomes the default only if that interval clears zero. No box deck holds Idiosyncresis, so the box's games
are unchanged.

**Test:** `CorpCodexV20Tests.IdiosyncresisIsAdvancedForItsPayout` (PT Untaian against Magdalene on Elevation, action 314:
v34 doesn't advance it, v39 does).

**Result.** Level, not shipped: v39 − v34 is −0.0013 [−0.0150, +0.0113] in paired score on 800 Elevation deals (about −1
Elo), with 116 deals changed and 35 results. The default stays Corp v34; v39 stays constructible (`standard-c39`). The
card's payout arrives a turn after its click and credit, and in that turn the Runner often accesses and trashes it (an
advanced card in a remote reads as an agenda), so working it is worth about what clicking for credits is. The sweep's
other finding, Plutus never rezzed, is left for a later step.

## Runner v38 confirmation (14 October 2026)

Runner v38 (Topan's empty grip) was level on its declared run, +5 Elo [−5, +15] on 1,600 box deals (seed 8), but read
+0.0213 [+0.0037, +0.0425] in paired score against v37 on the misplay sweep's 800 box deals (seed 21), a set played for
the sweep, not to judge it.

**Declared before running it:** 1,600 fresh box deals (seed 25) against Runner v37, judged by the deal-paired interval;
v38 becomes the default only if that interval clears zero. Seeds 8 and 21 are not pooled with it.

**Result.** Level, not shipped: v38 − v37 is −0.0069 [−0.0225, +0.0082] in paired score on 1,600 box deals (about −5
Elo), with 489 deals changed and 153 results; Topan's four matchups read −0.08 to +0.01, each interval admitting zero.
With the declared run (+5 [−5, +15]), two judged runs agree that v38 is level; the sweep's +0.021 was a third set's noise.
The default stays Runner v37.

## The versions never shipped, removed (15 October 2026)

Corp v38 (LEO's identity kept live), Corp v39 (Idiosyncresis worked) and Runner v38 (Topan's empty grip) were level on
their declared ladders and are removed, with their ladder entrants (`standard-c38`, `standard-c39`, `standard-r38`),
tests and fixtures, after chiriboga's rule that a failed idea's code goes and its record stays (as #145 did). Their
records above stand. The live versions are Corp v31 and v34, and Runner v27, v28, v30, v32, v35 and v37; their games are
unchanged. The heuristic track pauses here for the Vantage Point card set (the search-first plan, section 10.4). It
resumes under [the bot plan](BOT_PLAN.md)'s next steps (19 October 2026).

## N1: Startup 2026 baseline and Runner fresh-remote audit (13 December 2026)

**Tooling changes:**
- `ai-ladder --entrants` now accepts a single entrant for self-play baselines (rejecting `--stop-when-clear` with
  fewer than two entrants).
- Added read-only `ai-fresh-remote <games-dir>` (`RunnerFreshRemoteAudit`) to measure how often the Runner checks a
  fresh, unadvanced face-down remote install on the immediately following Runner turn (catching basic runs, run events,
  and abilities; splitting bare vs. iced and public-info affordable with grip ≥ 3).

**Baseline run:** `ai-ladder --content startup-2026 --entrants standard --deals 400 --seed 1 --workers 12 --verify-replays-every 8`
(Corp v34 vs. Runner v37, official content `236140cf`, pool `startup-2026-v1`):
- **Overall:** 400 games, 0 capped, 0 errors; Corp **53.0%**, Runner **47.0%** (2m37s).
- **Per-deck win rates:**
  - Corp: `startup-precision-design-campaigns` 85.2% (54), `startup-zwicky-measured-response` 72.9% (48),
    `startup-reality-plus-tags` 70.8% (48), `startup-built-to-last` 56.2% (48), `startup-melies-u` 44.2% (52),
    `startup-editorial-tempo` 35.4% (48), `startup-au-co-upgrades` 33.3% (48), `startup-leo-glacier` 25.9% (54).
  - Runner: `startup-zahya-runs` 61.2% (67), `startup-muslihat-clean-getaway` 50.7% (67),
    `startup-loup-cookbook` 43.3% (67), `startup-tao-overlap` 42.4% (66), `startup-magdalene` 42.4% (66),
    `startup-ryo-chain-reaction` 41.8% (67).
- **Oddity lints (`ai-lint`, 400 games, 4,283 findings):**
  - Top Corp leaks: `agenda-stolen-from-remote` **0.658/game** (263 in 184/400), `central-open-remotes-grow` 0.218/game,
    `advanceable-ice-idle` 0.200/game, `agenda-unprotected-at-turn-end` 0.188/game, `draw-into-hq-flood` 0.110/game.
  - Top Runner leaks: `runner-runs-on-thin-grip` 3.972/game, `runner-ends-turn-tagged` 2.460/game,
    `remote-scored-uncontested` 1.402/game, `runner-banks-credits` 1.028/game, `runner-flatlined` 0.115/game (46/400).
- **Belief (`ai-belief`, 20,439 slots):** above prior on every tier — Easy log-loss 3.642 (prior 3.826), top-1 9%
  (prior 2%); Standard 3.448 (prior 3.826), top-1 15% (prior 2%); Hard 1.736 (prior 1.837), top-1 29% (prior 22%).
- **Misplay sweep (`ai-offers`, 0% taken on high-offer cards):** confirms `Plutus` (never rezzed), `Idiosyncresis`
  (never rezzed/advanced), and `Syailendra` (never advanced), and adds three Runner cards for N4: `Conduit` (0%
  installed across Loup, Magdalene, Zahya), `“Knickknack” O’Brian` (0% in Magdalene, 12.4/game), and `Rent Rioters`
  (0% in Ryo, 17.4/game).

**Runner fresh-remote audit (`ai-fresh-remote`, Chiriboga T2 check):**
- **Overall:** 2,084 fresh unadvanced face-down remote opportunities across 400 games; **1,086 checked (52.1%)**; 752
  agendas, 243 checked, 115 stolen.
- **Bare remotes (0 ICE):** all 513/790 (**64.9%**); affordable (grip ≥ 3) **400/573 (69.8%)**.
- **Iced remotes (1+ ICE):** all 573/1,294 (**44.3%**); affordable (grip ≥ 3) **376/626 (60.1%)**.
- **Per Runner deck (affordable check rate):** Ryo 71.2% (136/191), Muslihat 70.0% (168/240), Zahya 66.0% (128/194),
  Loup 65.5% (144/220), Tao 58.4% (104/178), Magdalene 54.5% (96/176).
- **Verdict:** Runner v37 does **not** have chiriboga's T2 blind spot (69.8% affordable bare check rate vs. chiriboga's
  ~10–20%). No Runner T2 fix is needed; Startup 2026 ladders are safe to judge Corp N3 changes.

## N2: Paired target metric and guards on `ai-ladder` (13 December 2026)

**Tooling only; no bot behaviour change.**
- Added `LadderMetrics` (`src/Netrunner.Match/LadderMetrics.cs`) and `RatingLadder.EvaluateGate`
  (`src/Netrunner.Match/RatingLadder.Gate.cs`), wired into `ai-ladder` via `--side corp|runner`,
  `--target <metric>[:higher|:lower]`, and `--guard <metric>=<tolerance>[:higher|:lower]`.
- Metrics: `score`, separate `hq-steals`, `rd-steals`, `remote-steals`, `archives-steals`, `central-steals`,
  `agendas-scored` (Corp score-zone transitions), `turns`, `lint:<oddity-lint-id>`, and `use:<card-title>`.
- Requires `--deals` and two entrants; resamples per-deal paired differences with the same deterministic bootstrap as
  `ComparePaired`. Targets require the 95% interval to clear zero in the improvement direction with ≥ 1 changed deal;
  guards require the 95% interval not to regress past `tolerance`. Zero cost when no `--target`/`--guard` is passed.
- Verified with 17 unit tests (`LadderMetricsTests`), 205 CLI tests (`AiLadderCommandTests`), and a 12-deal Startup 2026
  official smoke run (`easy,standard --side corp --target score --guard rd-steals=0.5 --guard hq-steals=0.5
  --guard lint:agenda-stolen-from-remote=0.5`: 48 games, 0 errors, exact agreement with `ComparePaired`).

## N3: Corp v35 (marginal ICE + stateless scoring plan, and surgical rez-readiness) — not shipped (13 December 2026)

**Goal:** reduce `agenda-stolen-from-remote` (0.658/game on Startup 2026) without losing Elo, starving R&D or HQ, or
slowing Corp scoring tempo.

**Declared N2 gate (Startup 2026, 400 deals = 1,600 games per run, `--side corp`):**
- Target: `lint:agenda-stolen-from-remote:lower`
- Guards: `score=0.05`, `rd-steals=0.25`, `hq-steals=0.25`, `agendas-scored=0.20`

**Candidates tested against Corp v34 (`standard` vs. `standard-c35`, 0 capped, 0 errors across all runs):**

| Variant (seed) | Deals | `agenda-stolen-from-remote` | `score` | `rd-steals` | `hq-steals` | `agendas-scored` | Gate |
|---|---:|---|---|---|---|---|---|
| I2+I10 v2: R&D=1.0, Protect=320 (seed 101) | 400 | **−0.123 [−0.258, −0.005] pass** | +0.015 [−0.043, +0.063] pass | +0.068 [−0.123, +0.263] **fail** | −0.028 [−0.230, +0.168] pass | +0.070 [−0.095, +0.220] pass | **fail** |
| I2+I10 v3: R&D=1.35, Protect=260 (seed 202) | 400 | −0.038 [−0.133, +0.083] **fail** | +0.015 [−0.040, +0.063] pass | **−0.213 [−0.410, −0.017] pass** | +0.125 [−0.128, +0.355] **fail** | −0.055 [−0.213, +0.150] **fail** | **fail** |
| I2+I10 v4: R&D=1.15, Protect=300, HQ≥0.5 (seed 303) | 400 | −0.110 [−0.205, +0.003] **fail** | −0.013 [−0.073, +0.040] **fail** | +0.033 [−0.198, +0.228] pass | +0.040 [−0.160, +0.230] pass | +0.050 [−0.113, +0.204] pass | **fail** |
| Surgical: affordable-rez readiness + occupied-remote protection (seed 404) | 400 | **−0.135 [−0.190, −0.085] pass** | +0.003 [−0.028, +0.033] pass | +0.048 [−0.058, +0.148] pass | **+0.155 [+0.050, +0.288] fail** | +0.030 [−0.043, +0.100] pass | **fail** |

**What the 6,400 games showed:**
- The split N2 guards (`hq-steals` and `rd-steals`) worked as intended. In the full I2+I10 bundle, shifting ICE toward
  remotes reduced remote steals (`−0.123`) while nudging R&D steals past guard (`+0.068`, upper `+0.263`); shifting
  weight back toward R&D cut R&D steals (`−0.213`) at the cost of remotes and HQ; the midpoint was level (`−0.013`
  score).
- Isolating only the affordable-rez readiness gate + occupied-remote protection cut `agenda-stolen-from-remote` sharply
  (`−0.135 [−0.190, −0.085]`, 79 changed deals) with zero R&D harm and level win rate (`+0.003 [−0.028, +0.033]`), but
  shifted almost the exact same agenda points into HQ (`hq-steals +0.155 [+0.050, +0.288]`). Holding agendas out of
  remotes when the Corp is already credit-starved transfers the leak into HQ rather than winning more games.

**Disposition:** **not shipped.** Per our failed-gate rule, the unshipped `CorpHeuristicPolicy.V35` / `standard-c35` code
and tests were removed while keeping this record. The default remains **Corp v34**.

## N4: Unused cards from the Startup 2026 sweep — Corp v35 shipped, Runner v38 not shipped (13 December 2026)

### Corp v35 (`Syailendra` + `Plutus`) — shipped (new Corp default)

**Changes (`CorpHeuristicPolicy.Development.cs`):**
- `AdvanceIceV11` now reads trigger-based `SourceAdvancementAtLeast` thresholds (handling `Syailendra`'s 3-counter
  encounter trigger) in addition to `ValueModifiers`.
- `Rez` now values `TurnBegin` Archives-transaction replay assets (`Plutus`) as turn-income assets (`perTurn = 3`,
  waiting for the end of the Runner's turn) when Archives holds ≥ 2 transaction operations and HQ holds ≥ 3 non-agenda
  cards to pay the trash-3 rez cost safely.

**Declared N2 gate (Startup 2026, 400 deals = 1,600 games, seed 1, `--side corp`, 0 capped, 0 errors):**
- `use:Syailendra`: **0.1075 → 0.4200 (`+0.3125 [+0.2124, +0.4557]`, 34 changed deals, pass)**
- `use:Plutus`: **0.0000 → 0.0625 (`+0.0625 [+0.0125, +0.1201]`, 6 changed deals, pass)**
- `score` (guard `0.04`): **0.5300 → 0.5300 (`0.0000 [-0.0200, +0.0175]`, 41 changed deals, pass)**

**Harm guards (240 deals = 960 games each, seed 1, `--side corp`, `--guard score=0.04`, 0 capped, 0 errors):**
- Core Battle Box (`gateway-elevation`): **0.5708 → 0.5708 (`0.0000 [-0.0208, +0.0208]`, 17 changed deals, pass)**
- System Gateway (`gateway`): **0.5500 → 0.5500 (`0.0000 [0.0000, 0.0000]`, 0 changed deals, pass)**

**Budget-scaling ladder & anchors (Corp v35 + Runner v37 defaults, 0 capped, 0 errors):**
- Budget-scaling (`startup-2026`, `standard-x4` − `standard-x1`, 240 deals = 960 games, seed 1): Corp **+53 Elo [19, 87]**
  (`+0.0813 [+0.0291, +0.1313]`, `separated=true`), Runner **+20 Elo [−18, 58]** (`+0.0313 [−0.0230, +0.0750]`).
- Anchors (`gateway-elevation`, `standard` − `standard-m5`, stopped clear at 48 deals = 192 games, seed 1): Corp
  **+181 Elo [99, 269]** (`+0.1979 [+0.1143, +0.2813]`, `separated=true`), Runner **+385 Elo [315, 484]**
  (`+0.4479 [+0.3646, +0.5625]`, `separated=true`).

**Disposition:** **shipped.** `CorpHeuristicPolicy.PolicyVersion` promoted to **V35** (`standard-c35`).

### Runner v38 (`Conduit` + `Rent Rioters` + `“Knickknack” O’Brian`) — not shipped (pruned)

**Changes tested:** installing multi-access `StartRun` programs (`Conduit`, +320), click-to-cash-out economy resources
(`Rent Rioters`, `(payout - clickCost) * 45`), and `RunBegan` draw+credit resources (`“Knickknack” O’Brian`, +200).

**Declared N2 gate (Startup 2026, 400 deals = 1,600 games, seed 1, `--side runner`, 0 capped, 0 errors):**
- `use:Conduit`: **0.1600 → 0.5625 (`+0.4025 [+0.2620, +0.6058]`, 69 changed deals, pass)**
- `use:Rent Rioters`: **0.0075 → 0.3175 (`+0.3100 [+0.2225, +0.4126]`, 45 changed deals, pass)**
- `score` (guard `0.04`): **0.4700 → 0.4325 (`-0.0375 [-0.0701, -0.0025]`, 151 changed deals, fail)**

**Disposition:** **not shipped.** Spending 3–4 credits installing those cards lost `-3.75%` Runner win rate; code
pruned per our failed-gate rule. Default Runner remains **v37**.

## N5: Conclusion gate and policy freeze (13 December 2026)

Final full verification on the frozen default policies (**Corp v35** + **Runner v37**):

- **Startup 2026 tier ladder (`random,contract,easy,standard`, 96 deals = 1,536 games, seed 1, 4 capped, 0 errors):**
  - Corp: `random (0)` < `contract (+65 [24, 108])` < `easy (+392 [359, 436])` < `standard (+514 [469, 563])` —
    `separated=true`.
  - Runner: `random (0)`, `contract (−17 [−54, 19])` < `easy (+290 [248, 328])` < `standard (+351 [316, 393])` —
    `easy < standard` separated (`+61 [22, 101]`).
- **Startup 2026 `standard` vs. `hard` (96 deals = 384 games, seed 1, 0 capped, 0 errors):**
  - Corp: `hard − standard = +27 Elo [−24, 70]` (`+0.0417 [−0.0365, +0.1043]`).
  - Runner: `hard − standard = +74 Elo [20, 130]` (`+0.1146 [+0.0103, +0.2033]`, `separated=true`).
- **Budget-scaling & anchors (recorded in N4 on the same frozen defaults):**
  - Startup 2026 `standard-x4 − standard-x1` (240 deals / 960 games): Corp **+53 Elo [19, 87]** (`separated=true`),
    Runner **+20 Elo [−18, 58]**.
  - Core Battle Box anchors `standard − standard-m5` (48 deals / 192 games): Corp **+181 Elo [99, 269]**, Runner
    **+385 Elo [315, 484]**.
- **Harm guards (recorded in N4 on the same frozen defaults):** Core Battle Box `0.0000 [−0.0208, +0.0208]` (240 deals /
  960 games); System Gateway `0.0000 [0.0000, 0.0000]` (240 deals / 960 games).
- **Belief (`ai-belief` on Startup 2026 `hard-games`, 20,991 slots):** above prior on every tier — Easy log-loss `3.628`
  (prior `3.820`), top-1 `9%` (prior `2%`); Standard `3.450` (prior `3.820`), top-1 `15%` (prior `2%`); Hard `1.734`
  (prior `1.830`), top-1 `29%` (prior `22%`).
- **Puzzles (`ai-puzzles`):** `gateway-elevation` **28/29**, `nsg-core-sets` **5/5**.
- **Per-slice fuzz (`--games-per-pairing 8 --verify-replays-every 8 --workers 12`):**
  - `startup-2026`: **1,152/1,152 Terminal**, **144/144 replays verified**, 0 errors.
  - `gateway-elevation`: **288/288 Terminal**, **36/36 replays verified**, 0 errors.
- **Headless test suites & performance:** `PolicyPerformanceTests` **2/2**, `Netrunner.Core.Tests` **846/846**,
  `Netrunner.Cards.Tests` **766/766**, `Netrunner.AI.Tests` **187/187**, `Netrunner.Cli.Tests` **206/206**.

**Conclusion:** Bot development and research are **concluded**. Defaults are frozen at **Corp v35** and **Runner v37**,
the finished N1–N5 plan is archived in [history/BOT_PLAN_HEURISTIC_FINAL.md](history/BOT_PLAN_HEURISTIC_FINAL.md), and
future bot work follows [NEW_CARD_SET_PLAYBOOK.md](NEW_CARD_SET_PLAYBOOK.md) in maintenance mode.
