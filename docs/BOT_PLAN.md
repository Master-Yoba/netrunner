# Bot plan (final track to conclusion)

Status: **authoritative** for concluding bot (AI opponent) development and research, 13 December 2026. The evidence for
every policy version is in [BOT_VERSIONS.md](BOT_VERSIONS.md). The search-first plan this replaces, with its research
findings, is in [history/BOT_PLAN_SEARCH_FIRST.md](history/BOT_PLAN_SEARCH_FIRST.md), and its steps are in
[history/BOT_PLAN_STEPS.md](history/BOT_PLAN_STEPS.md).

This plan defines the realistic remaining work needed to ship a solid, well-verified opponent across Startup 2026 and
our core pools, then **conclude open-ended bot research**. Once section 5's conclusion gate (N5) passes, this document
moves to `docs/history/` and ongoing bot work switches to maintenance mode driven by
[NEW_CARD_SET_PLAYBOOK.md](NEW_CARD_SET_PLAYBOOK.md).

## 1. Where the bots are

- **Defaults: Corp v34 and Runner v37.** Easy, Standard and Hard are tiers of the same heuristic policies:
  - the Corp's Standard adds a small 3×3 turn planner;
  - each side's Hard adds its own planner;
  - Hard knows the opponent's decklist, Standard knows the card pool, and Easy forgets (A9).
- **Deck pools:**
  - the Core Battle Box, the ladder pool the earlier heuristic track was measured on;
  - System Gateway, Gateway + Elevation, NSG Core Sets, and the Elevation and Vantage Point simulation decks;
  - since VP.8, **Startup 2026**: 14 tournament lists, 48 pairings, `--content startup-2026`.
- **Startup 2026, first ladder** (VP.8: random, contract, easy and standard; 1,536 games, 0 errors): both sides order
  random < contract < easy < standard. Only the Corp's order separates; the Runner's random and contract don't.
  `ai-belief` is above its prior on every tier.
- **What the research found** (search-first, closed 9 October 2026): more search budget, fitted leaves and learned
  rankers don't make the bots stronger; missing strategic knowledge in the heuristic does. The record is
  [section 10](history/BOT_PLAN_SEARCH_FIRST.md#10-after-the-research-9-october-2026) of the old plan. Search, leaves and
  the apprentice are not reopened.

## 2. How the work is done: the heuristic track

The heuristic is improved one concept at a time against [STRATEGY_FUNDAMENTALS.md](STRATEGY_FUNDAMENTALS.md) (rules R01
to R24, C01 to C24) and the Core Battle Box matchup notes ([PT Untaian](MATCHUP_PT_UNTAIAN.md),
[Zwicky](MATCHUP_ZWICKY.md), [LEO](MATCHUP_LEO.md), [Nebula](MATCHUP_NEBULA.md)).

1. **Find a misplay by counting games, not by reading one.** The tools are:
   - per-deck win rates, and click and card use per deck (Runner v35 found Madani this way);
   - the misplay sweep (`ai-offers`), which finds cards offered often and never taken;
   - the lints (`ai-lint`);
   - `ai-ladder-diff`, which finds a candidate's first departure in each changed game.
2. **State a rule, not a card,** unless the card really is unusual. The reason string carries the rule ID
   (`"R16/asset-trash"`).
3. **Ship only on the ladder.** One policy version per batch, with a puzzle per rule, the regret line, the lints, and
   the ladder on the target pool, plus Gateway and Core Battle Box for harm (section 4).
4. **Prune unshipped versions.** Following chiriboga's rule (already applied to Corp v38/v39 and Runner v38), remove
   code for candidates that fail their gate while keeping their record in [BOT_VERSIONS.md](BOT_VERSIONS.md).

What eleven batches taught (the H3 batches in [BOT_VERSIONS.md](BOT_VERSIONS.md)):
- **Only clear, large misplays ship:** Runner v30, v32, v35 and v37; Corp v34. Deck-specific tweaks with a plausible
  mechanism landed inside the noise.
- **Fixing how lost games end doesn't move Elo;** the decisions that matter come earlier, in winnable games.
- **A change confined to one deck is diluted** about fourfold on a seven-deck ladder.
- **Never trust one matchup cell,** only the ladder's paired interval.

## 3. Measurement

| Instrument | What it says | Where |
|---|---|---|
| Regret suite (teacher v3) | Paired regret of a version on held-out roots; per change | `ai-regret`, `bot-check` |
| Puzzles | One rule's position with one fact changed | `data/ai/puzzles/`, `ai-puzzles` |
| Lints (Oddity) | Counts of the strategy guide's mistakes over saved games | `ai-lint` |
| Misplay sweep | Each deck's plays offered against taken | `ai-offers` |
| Ladder | Elo with paired, deal-resampled intervals and the deals a candidate changed | `scripts/ai-ladder.sh` |
| Ladder diff | Each changed game's first decision where the versions diverge | `ai-ladder-diff` |
| Belief | Tracker accuracy against its prior | `ai-belief` |

**Ship rule** (each version's record states it before its run): the ladder's lower bound above zero on the target pool,
and no harm on Gateway or the Core Battle Box. Step N2 adds a paired target metric and guard tolerances beside Elo.

## 4. Verification tiers

`AGENTS.md` gives the commands. These are the tiers it refers to.

| When | What | Time |
|---|---|---|
| Per change | `BOT_CHECK_SUITES=1 make bot-check`; `ai-regret score` on the target pool; `ai-puzzles`; lint counts on the last saved run | about 20 min |
| Per candidate that claims strength | Fast ladder of about 400 deals (what 10 minutes buys) on the target pool, `--stop-when-clear`; 240 deals on Gateway for harm | about 15 min |
| Per policy version | Budget-scaling ladder; anchors; `PolicyPerformanceTests` on the reference box; the record in `BOT_VERSIONS.md` | about 30 min |
| Per batch, before push | `make gates REF=<commit>`; per-slice fuzz on the pools `scripts/affected-pools.sh` lists | about 30 min |

A change that moves no number (regret, puzzles, lints, ladder) is not shipped as a behaviour change.

## 5. Final steps to conclude bot development

Five bounded steps, in order. Each step is a batch with its own record in [BOT_VERSIONS.md](BOT_VERSIONS.md). Stop and
proceed to N5 once N1–N4 are complete; do not add new open-ended research items here.

- **N1. Startup 2026 baseline and Runner fresh-remote audit.**
  - Make Startup 2026 (`--content startup-2026`) the target pool and record a 400-deal baseline of Standard against
    itself: per-deck win rates, Oddity lint counts, and the `ai-offers` sweep.
  - Keep the Core Battle Box as a harm guard beside System Gateway. Add Startup regret roots and puzzles only when a
    batch needs them, not up front.
  - **Audit for chiriboga's T2 blind spot ([notes](CHIRIBOGA_NOTES.md#update-13-december-2026-final-activity-up-to-6-november-2026)):**
    from the saved baseline games, measure how often Runner v37 checks a fresh, unadvanced remote install it can afford
    to breach. Chiriboga found its Runner ignored ~90% of fresh remotes, which caused AI-vs-AI batches to reward Corp
    policies that installed agendas into bare remotes. If our Runner shows the same blind spot, ship a targeted Runner
    fix (fresh-remote check priority when affordable, with a grip-size flatline guard against Snare!-class traps)
    *before* running Corp N3 ladders.
- **N2. Target metric and guards on the ladder (chiriboga F11, refined by I2.2).**
  - A batch names one target (a lint count or per-game rate) and guards with tolerances before its run; `ai-ladder`
    reports each metric's paired, deal-resampled interval beside Elo.
  - **Split central steals into HQ steals and R&D steals separately:** chiriboga's I2 passed a combined central-steal
    guard while starving R&D of early ICE (`+0.35` R&D points stolen/game). Separate HQ and R&D guards catch that trade.
  - The ship rule becomes: the target moves the right way and no guard is broken. Tooling only; no behaviour change.
- **N3. Corp remote scoring: marginal ICE plus stateless scoring plan (chiriboga I2 + I10).**
  - Targets our largest Corp leak (agendas stolen from remotes: 0.71 a game on the box, mostly behind one rezzed ICE).
  - **Marginal ICE placement (I2):** pick the ICE and server that most improve server security against the Runner's
    public capability, weighted by breach consequence, rather than card order and static server value.
  - **Stateless scoring plan (I10):** recompute a simple scoring plan each click (no persistent plan state):
    `score-this-turn → install in an absolutely ready remote → protect the target remote with I2-ranked ICE (up to 3
    ICE) → reserve credits so spare clicks don't break the plan`, yielding to critical central-breach defense.
  - **Guardrails from chiriboga's failures:**
    - remote readiness must be **absolute** (Runner's public breach margin), *never* relative to HQ (chiriboga's
      HQ-relative fallback jumped AI-vs-AI wins while losing three agendas in one human playtest);
    - target: remote steals per game; guards: Elo, **R&D steals**, **HQ steals**, and Corp tempo (agendas scored by
      turn);
    - do **not** hardcode an HQ-first, R&D-second opening ICE rule (chiriboga's I2.3 failed its 7,000-pair gate
      decisively).
- **N4. Unused cards and one bounded Startup 2026 deck-gap pass.**
  - Address the four Gateway/Elevation cards the Startup sweep found unused: `Idiosyncresis` and `Plutus` (never
    rezzed), `Syailendra` (never advanced), and `Tread Lightly` (never played). Measure each with N2's use-rate target
    and Elo as guard; drop any card whose fix still loses or fails to hold Elo (Corp v39's Idiosyncresis was level
    because the Runner trashes it before payout).
  - Run one time-boxed diagnostic pass on the Startup 2026 decks with the widest win-rate gaps from N1, checking
    Vantage Point mechanics first (Méliès U's secret copy, Reality Plus's tags, Read-Write Share's face-down hosting).
    Ship only clear, large misplays; stop once no clear high-impact misplay remains.
- **N5. Conclusion gate and freeze.**
  - Run the final full verification on the frozen default policies:
    - budget-scaling ladder (`random < contract < easy < standard < hard`) and anchors on Startup 2026;
    - harm-guard ladders on Core Battle Box and System Gateway;
    - `ai-belief` above prior on every tier of Startup 2026;
    - `PolicyPerformanceTests` on the reference box;
    - `make gates REF=<commit>` and a 10,000-game fuzz (with replay verification) on any affected pool if engine or
      card code changed.
  - Record the final frozen versions and numbers in [BOT_VERSIONS.md](BOT_VERSIONS.md), update `README.md` and
    `docs/README.md`, and move this plan to `docs/history/BOT_PLAN_HEURISTIC_FINAL.md`.
  - Bot development enters **maintenance mode**.

## 6. After conclusion: maintenance mode and new card sets

Once N5 closes, we do not run open-ended Elo campaigns. Bot changes happen only for:
1. **New card sets** — following [NEW_CARD_SET_PLAYBOOK.md](NEW_CARD_SET_PLAYBOOK.md) (contract agent coverage,
   non-default card valuations, A9 hidden-zone tracking, per-batch `ai-offers` sweep, and no-regression checks).
2. **Confirmed bugs or egregious misplays** — fixed with a focused regression test/puzzle and verified with `bot-check`
   plus harm guards on `scripts/affected-pools.sh`.

## 7. Not doing

- **Bluffing and deception** (remote deception profiles, lockout honesty, consequence-weighted central pressure):
  chiriboga gated all three and all three failed ([notes](CHIRIBOGA_NOTES.md#update-19-october-2026)).
- **Hardcoded opening ICE placement** (chiriboga I2.3, HQ-first then R&D): failed its 7,000-pair gate (`-5.5%` Corp
  win rate, `-0.52` points scored).
- **Search, leaf fitting and the apprentice:** closed by the research (section 1).
- **Phase-aware `ai-offers` sweep (old N6):** open-ended exploration; out of scope for concluding the bot track.
- **Runner single cost scale (old N7) and T3 expected-trap-cost model:** Runner losses have traced to valuation rather
  than path choice. Keep chiriboga's T3 split (expected trap cost for run valuation vs. worst-case plausible damage for
  flatline safety) as a reference note if a future card set's trap density ever makes it necessary.
- **Replacing ladders with manual-only playtesting:** chiriboga pivoted away from batch gates because of its Runner's
  T2 blind spot; auditing for T2 in N1 lets us keep our faster, reproducible paired ladders.
- **LLM games and reviews:** an outside-player arm runs only when the user asks
  ([history/BOT_LOOP_WORKFLOW.md](history/BOT_LOOP_WORKFLOW.md)).
