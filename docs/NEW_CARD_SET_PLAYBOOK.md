# New card set playbook

Status: **authoritative** operational guide for adding future Netrunner card sets after the bot plan
([BOT_PLAN.md](BOT_PLAN.md)) concludes. Built from the Elevation and Vantage Point milestones
([history/VANTAGE_POINT_PLAN.md](history/VANTAGE_POINT_PLAN.md)) and designed so new sets ship cleanly without
reopening open-ended bot research.

## 1. Guiding principles

- **Engine first, declarative cards second.** Add missing rules primitives in dedicated slices before binding cards.
  Track core growth with `make core-growth` (E6 target: ≥ 80% of card-batch work in `Netrunner.Cards` with no
  `Netrunner.Core` changes past the primitive slice).
- **Bot competence, not a new research track.** For a new card set, the bot goal is that every card is legally played,
  sensibly valued, tracked across hidden zones, and never systematically unused — *not* chasing global Elo across
  unrelated decks.
- **Proportional verification.** Scope fuzzes and ladders using `scripts/affected-pools.sh` so changes only test the
  pools they can actually affect.

## 2. Set lifecycle

Each new card set follows four phases, tracked in a dedicated `docs/<SET>_PLAN.md` and `docs/<SET>_PROGRESS.md` while
active, then moved to `docs/history/` once its milestone gate passes:

1. **Preparation slice (`<SET>.1`):**
   - Pin and ingest official card metadata (`scripts/update-card-data.sh` / local-only snapshot).
   - Write a primitive audit (`<SET>_PRIMITIVES.md`) mapping every card to existing or missing engine primitives, timing
     windows, hidden zones, and client states.
   - Register the set in the coverage registry and add format/pool/deck stubs.
2. **Primitive slices (`<SET>.2`, `<SET>.4`, ...):**
   - Implement engine primitives in `Netrunner.Core` with unit tests and CR-cited timing scenario fixtures.
   - Add A9 belief-tracker support for any new hidden zone, face-down host, or reveal event.
   - Update `Netrunner.AI`'s run/economy model for any new payment fund or access/steal cost mechanic (e.g., bad
     publicity funds, stealth credits, additional steal/score costs).
3. **Card batches (`<SET>.3`, `<SET>.5`, ...):**
   - Group 10–30 cards per batch by shared primitives and run the per-batch checklist (section 3).
4. **Integration and milestone gate (`<SET>.final`):**
   - Validate official/tournament decks and new play formats; expose them in the Godot menu and save format.
   - Run the milestone gate checklist (section 5), then archive the set's plan, audit, and progress docs to
     `docs/history/`.

## 3. Per-batch checklist

Complete every item before closing a card batch:

1. **Declarative specs:** bind every card in `src/Netrunner.Cards/<Set>/` and register it in the catalog. Review each
   spec against the full printed card text.
2. **Tests:** at least one positive test per card; negative, interaction, and ruling-derived tests proportional to
   complexity; observation tests for every reveal, hidden zone, or face-down host.
3. **Coverage & E6:** mark the batch complete in the registry, regenerate coverage reports (`verify.sh` shows no drift),
   and record `make core-growth` (below 80% triggers a primitive design review).
4. **Bot competence (section 4):**
   - contract agent handles every new decision cleanly;
   - heuristic bots have non-default valuations for new cards that need them, with a saved-game regression test for
     non-obvious valuations;
   - run `ai-offers` (the misplay sweep) over a ladder of simulation decks holding the batch's cards so any card that is
     installed/offered repeatedly and never used, rezzed, or advanced is caught while the batch is still open.
5. **Proofs:** extend the set's simulation decks and run the batch's seed-pinned headless proof.
6. **Client:** present every new game state in a smoke-flagged Godot scene; keep M3, latency, and main-menu smokes
   green.
7. **Progress:** record status, deviations, E6 numbers, and evidence pins in `<SET>_PROGRESS.md`.

## 4. Bot maintenance contract for new sets

After bot research concludes, handle bot work for a new card set under these strict boundaries:

### Required for every new set

- **Contract agent completeness:** zero unhandled prompts, stalls, or illegal choices across all new cards.
- **Card valuations:** add declarative/rule-based valuations in `Netrunner.AI` for new cards whose default valuation
  would misplay them (e.g., conditional economy, counter-scaling assets, run events, alternative score/steal costs).
- **Hidden-zone tracking (A9):** wire any new hidden zone or reveal mechanic into the belief tracker and verify
  `ai-belief` stays above its prior on the new pool.
- **Per-batch `ai-offers` sweep:** no card in the new set is repeatedly installed or offered and never used/rezzed/
  advanced without a documented reason (such as a known low-priority situational card).
- **Pool validation:** on the new set's deck pool, run a ladder confirming:
  - clean tier ordering (`random < contract < easy < standard`, and `hard` where applicable);
  - zero crashes, timeouts, or replay mismatches;
  - no deck with a broken-play warning.
- **No regression on existing pools:** if a policy version bumped, run a 240-deal harm guard on `System Gateway` and a
  400-deal harm guard on `Startup 2026` (or the pools listed by `scripts/affected-pools.sh`) confirming Elo and guards
  hold.

### When a new set *may* touch core bot heuristics

Do **not** reopen general heuristic tuning during a card set. Core heuristic changes (outside card-specific valuations)
are allowed **only** when:
1. A new set mechanic causes a systematic misplay visible in the new pool's `ai-offers` sweep, Oddity lints, or a
   persistent deck win-rate gap (> 15 percentage points from the pool mean), **and**
2. The change is scoped strictly to that mechanic, declared with an N2 target metric and harm guards (including separate
   HQ and R&D steal guards for Corp changes) before running the ladder, and pruned if its gate fails.

### Policy versioning in maintenance mode

- Only bump the policy version when a set changes bot decisions on existing or new pools.
- Keep one concise entry per bumped version in [BOT_VERSIONS.md](BOT_VERSIONS.md) (what changed, target/guard results,
  and harm-guard summary).

## 5. Milestone gate checklist

Before merging a completed card set and archiving its docs to `docs/history/`:

- [ ] **Coverage:** 100% of set cards bound, tested, and checklist-complete; no coverage drift; `CARD-401` green.
- [ ] **E6:** each card batch ≥ 80% with no Core edits past its primitive slice; whole-set report recorded.
- [ ] **Formats & decks:** new format(s) load and validate; every included deck plays human-vs-bot in both seats through
      the Godot client; saves round-trip the format cleanly.
- [ ] **Hardening:** 10,000 clean official fuzz games on the new pool with every replay verified; `make verify`,
      `make m5-gate`, and `make ai-tactics-verify` green.
- [ ] **Bots:** all new cards played with zero errors; per-batch `ai-offers` sweep clean; new pool ladder orders tiers
      cleanly; `ai-belief` above prior; harm guards green on existing pools.
- [ ] **Client:** every new state presented; accessibility checked at 1920×1080 and 2560×1440; smoke matrices include a
      new-set deck.
- [ ] **Docs:** `<SET>_PLAN.md`, `<SET>_PRIMITIVES.md`, and `<SET>_PROGRESS.md` moved to `docs/history/`; `README.md`
      and `docs/README.md` updated with the new card count and formats.
