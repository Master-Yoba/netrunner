# Bot plan (concluded — maintenance mode)

Status: **concluded (maintenance mode)**, 13 December 2026. Open-ended bot development and research are complete.

- **Frozen default policies:** **Corp v35** (`corp-heuristic-v35`) and **Runner v37** (`runner-heuristic-v37`).
- **Completed plans & research history:**
  - Final heuristic track (N1–N5): [history/BOT_PLAN_HEURISTIC_FINAL.md](history/BOT_PLAN_HEURISTIC_FINAL.md)
  - Search-first research plan (closed 9 October 2026): [history/BOT_PLAN_SEARCH_FIRST.md](history/BOT_PLAN_SEARCH_FIRST.md)
    and [history/BOT_PLAN_STEPS.md](history/BOT_PLAN_STEPS.md)
  - Full evidence record (every policy version's numbers): [BOT_VERSIONS.md](BOT_VERSIONS.md)
  - External reference (closed): [CHIRIBOGA_NOTES.md](CHIRIBOGA_NOTES.md)
- **Future card sets:** follow [NEW_CARD_SET_PLAYBOOK.md](NEW_CARD_SET_PLAYBOOK.md).

## 1. Frozen bot summary

- **Defaults:** Corp v35 and Runner v37. Easy, Standard and Hard are tiers of the same heuristic policies:
  - Corp Standard adds a small 3×3 turn planner;
  - each side's Hard adds its own planner;
  - Hard knows the opponent's decklist, Standard knows the card pool, and Easy forgets (A9).
- **Verified pools:** Startup 2026 (`--content startup-2026`, 14 tournament decks, 48 pairings), Core Battle Box
  (`gateway-elevation`), System Gateway (`gateway`), NSG Core Sets, and the Elevation/Vantage Point simulation decks.
- **Final N5 conclusion snapshot (13 December 2026):**
  - Startup 2026 tier ordering: Corp `random < contract < easy < standard` fully separated (`+65`, `+327`, `+121` Elo);
    Runner `easy < standard < hard` separated (`+61`, `+74` Elo).
  - Budget-scaling (`standard-x4 − standard-x1`, Startup 2026): Corp `+53 Elo [19, 87]`, Runner `+20 Elo [-18, 58]`.
  - Anchors (`standard − standard-m5`, Core Battle Box): Corp `+181 Elo [99, 269]`, Runner `+385 Elo [315, 484]`.
  - `ai-belief`: above prior on every tier (Easy, Standard, Hard).

## 2. Maintenance-mode rules

Do not reopen open-ended Elo campaigns, search/leaf fitting, or deception/bluffing tracks. Bot changes happen only for:
1. **New card sets** — following [NEW_CARD_SET_PLAYBOOK.md](NEW_CARD_SET_PLAYBOOK.md) (contract-agent completeness,
   non-default card valuations, A9 hidden-zone tracking, per-batch `ai-offers` sweep, and harm guards).
2. **Confirmed bugs or egregious misplays** — fixed with a focused regression test/puzzle and verified with `bot-check`
   plus harm guards on `scripts/affected-pools.sh`.

## 3. Measurement instruments

| Instrument | What it says | Where |
|---|---|---|
| Regret suite (teacher v3) | Paired regret of a version on held-out roots | `ai-regret`, `bot-check` |
| Puzzles | One rule's position with one fact changed | `data/ai/puzzles/`, `ai-puzzles` |
| Lints (Oddity) | Counts of the strategy guide's mistakes over saved games | `ai-lint` |
| Misplay sweep | Each deck's plays offered against taken | `ai-offers` |
| Fresh-remote audit | Runner check rate on fresh unadvanced remote installs | `ai-fresh-remote` |
| Ladder & N2 gate | Elo + paired deal-resampled target/guard intervals (`--target`, `--guard`) | `scripts/ai-ladder.sh` |
| Ladder diff | Each changed game's first decision where two versions diverge | `ai-ladder-diff` |
| Belief | Tracker accuracy against its prior | `ai-belief` |

## 4. Verification tiers

`AGENTS.md` gives the commands. These are the tiers it refers to for any future maintenance-mode bot change:

| When | What | Time |
|---|---|---|
| Per change | `BOT_CHECK_SUITES=1 make bot-check`; `ai-regret score` on the target pool; `ai-puzzles`; lint counts on the last saved run | about 20 min |
| Per candidate that claims strength or ships a card valuation | Fast ladder of about 400 deals on the target pool with declared N2 `--target` / `--guard`; 240 deals on Gateway and Core Battle Box for harm | about 15 min |
| Per policy version | Budget-scaling ladder; anchors; `PolicyPerformanceTests` on the reference box; the record in `BOT_VERSIONS.md` | about 30 min |
| Per batch, before push | `make gates REF=<commit>`; per-slice fuzz on the pools `scripts/affected-pools.sh` lists | about 30 min |

A change that moves no number (regret, puzzles, lints, use rate, or ladder) is not shipped as a behaviour change; failed
candidates are pruned while keeping their record in [BOT_VERSIONS.md](BOT_VERSIONS.md).
