# Bot plan (final heuristic track, N1–N5)

Status: **completed and archived**, 13 December 2026. Bot development and research concluded on the frozen defaults
**Corp v35** and **Runner v37**; current maintenance-mode rules live in [../BOT_PLAN.md](../BOT_PLAN.md), the full
evidence record is in [../BOT_VERSIONS.md](../BOT_VERSIONS.md), and future card-set work follows
[../NEW_CARD_SET_PLAYBOOK.md](../NEW_CARD_SET_PLAYBOOK.md).

## Outcome of steps N1–N5 (13 December 2026)

- **N1. Startup 2026 baseline and Runner fresh-remote audit — DONE.**
  - Recorded the 400-deal Startup 2026 Standard baseline (Corp 53.0% / Runner 47.0%, 0 capped, 0 errors;
    `agenda-stolen-from-remote` 0.658/game; `ai-belief` above prior on every tier).
  - Added single-entrant `ai-ladder` support and the read-only `ai-fresh-remote` audit: Runner v37 checks **69.8%** of
    affordable bare fresh remotes (400/573) and **60.1%** of affordable iced fresh remotes (376/626) — confirming no
    chiriboga T2 blind spot.
- **N2. Paired target metric and guards on `ai-ladder` — DONE.**
  - Added `LadderMetrics` and `RatingLadder.EvaluateGate` (`--side`, `--target`, `--guard`) with separate `hq-steals`
    and `rd-steals` metrics, `lint:<id>`, `use:<title>`, and deal-resampled 95% confidence intervals (zero overhead when
    omitted).
- **N3. Corp remote scoring (chiriboga I2 + I10) — CLOSED, NOT SHIPPED.**
  - Tested both the full I2+I10 bundle (three 400-deal Startup 2026 runs, seeds 101/202/303) and a surgical
    affordable-rez readiness + occupied-remote protection isolation (seed 404, 400 deals) — 6,400 games total.
  - None passed both the target and all four guards: the surgical gate cut remote steals (`-0.135 [-0.190, -0.085]`) at
    level win rate (`+0.003`), but shifted `+0.155` points/game directly into `hq-steals` (`[+0.050, +0.288]`). Unshipped
    code was pruned.
- **N4. Unused cards from the Startup 2026 sweep — DONE.**
  - **Corp v35 shipped** as the new default (`Syailendra` trigger-threshold advancement + `Plutus` `TurnBegin`
    Archives-transaction replay): passed its 400-deal Startup 2026 N2 gate (`use:Syailendra +0.313`, `use:Plutus
    +0.063`, `score 0.000`), both 240-deal harm guards (Core Battle Box and System Gateway `0.000`), budget-scaling
    (`+53 Elo [19, 87]` on Startup 2026), and anchors (`Corp +181`, `Runner +385`).
  - **Runner v38 not shipped (pruned):** `Conduit` / `Rent Rioters` / `“Knickknack” O’Brian` raised use rates but
    dropped Runner win rate by `-3.75%` (`[-0.070, -0.003]`). Default Runner stays **v37**.
- **N5. Conclusion gate and freeze — DONE.**
  - Verified on frozen defaults **Corp v35** + **Runner v37** (see [../BOT_VERSIONS.md](../BOT_VERSIONS.md)):
    - Startup 2026 tier ladder (96 deals / 1,536 games, 0 errors): Corp `random < contract < easy < standard` fully
      separated (`+65`, `+327`, `+121` Elo); Runner `easy < standard` separated (`+61` Elo).
    - Startup 2026 `standard` vs `hard` (96 deals / 384 games, 0 capped, 0 errors): Corp `+27 Elo [-24, 70]`, Runner
      `+74 Elo [20, 130]` (`separated=true`).
    - `ai-belief` above prior on every tier (20,991 slots: Easy `3.628 < 3.820`, Standard `3.450 < 3.820`, Hard
      `1.734 < 1.830`).
    - `ai-puzzles`: 28/29 `gateway-elevation`, 5/5 `nsg-core-sets`.
    - Per-slice fuzz (`--games-per-pairing 8 --verify-replays-every 8`): `startup-2026` 1,152/1,152 Terminal (144
      replays verified), `gateway-elevation` 288/288 Terminal (36 replays verified).
    - Headless suites & performance: `PolicyPerformanceTests` 2/2, Core 846/846, Cards 766/766, AI 187/187, CLI 206/206.
