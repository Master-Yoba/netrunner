using System.Collections.Concurrent;
using System.Globalization;
using Netrunner.Cards;
using Netrunner.Core;
using Netrunner.Match;

namespace Netrunner.Cli;

public static partial class CliCommands
{
    /// <summary>
    /// ai-ladder [--content developer|official|gateway] [--entrants random,contract,easy-m5,standard-m5,easy,standard]
    /// [--seeds-per-pairing N | --deals N [--batch-deals B] [--stop-when-clear]] [--seed S] [--bootstrap N]
    /// [--action-cap N] [--workers 1..64] [--verify-replays-every N] [--output new-dir] [--json]
    /// [--side corp|runner] [--target METRIC[:higher|:lower]]... [--guard METRIC=TOLERANCE[:higher|:lower]]...
    /// Exit 0 when every seat separates in the expected order (and the gate passes when one is asked for), 1 when it
    /// does not or a game failed, 2 for invalid arguments.
    /// --deals (A1b) plays a fixed budget of deals spread over the pool's pairings; with
    /// --stop-when-clear it stops after any batch where every seat's difference is clear at 99%.
    /// --verify-replays-every N (bot plan S0.2; default 8, as fuzz uses) checks every Nth game as it is played (the
    /// per-action save-and-reload and the replay's verification) and plays the rest unchecked; 1 checks every game. A
    /// capped game's replay is always verified. A single --entrants value plays a self-play baseline (the entrant against
    /// itself in both seats); it has no seat differences to separate or clear, so --stop-when-clear is rejected for it.
    /// --target/--guard (bot plan N2) ask for a paired, deal-resampled gate on one side's per-game metrics -- score,
    /// the per-server steal points, agendas-scored, turns, lint:&lt;oddity-lint-id&gt; or use:&lt;card-title&gt; -- which
    /// needs --deals and exactly two entrants (the earlier entrant is the baseline, the later the candidate); --side
    /// picks the seat whose games are measured (corp by default). A target passes when its resampled difference is
    /// clearly on the improvement side and moved at least one deal; a guard passes while its regression stays within
    /// its tolerance. The verdict is reported as gate.passed (JSON) and "gate side=... status=..." (text), and a
    /// failing gate exits 1.
    /// </summary>
    private static int RunAiLadder(string[] args, TextWriter output, TextWriter error)
    {
        bool json = args.Contains("--json", StringComparer.Ordinal);
        string content = "official";
        string[] entrants = ["random", "contract", "easy", "standard"];
        int seedsPerPairing = 5;
        int? deals = null;
        int? batchDeals = null;
        bool stopWhenClear = args.Contains("--stop-when-clear", StringComparer.Ordinal);
        ulong seed = 1;
        int bootstrap = 200;
        int actionCap = RatingLadder.DefaultActionCap;
        int workers = 1;
        int verifyReplaysEvery = 8;
        string? destination = null;
        string? saveGames = null;
        string? sideText = null;
        PlayerSide side = PlayerSide.Corp;
        var targetSpecs = new List<(string Metric, LadderMetricDirection? Direction)>();
        var guardSpecs = new List<(string Metric, LadderMetricDirection? Direction, double Tolerance)>();
        var gateTargets = new List<LadderGateTarget>();
        var gateGuards = new List<LadderGateGuard>();
        try
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            // --target and --guard repeat; every other argument may appear only once.
            var repeatable = new HashSet<string>(StringComparer.Ordinal) { "--target", "--guard" };
            for (int index = 1; index < args.Length; index++)
            {
                if (args[index].StartsWith("--", StringComparison.Ordinal) && !repeatable.Contains(args[index]) && !seen.Add(args[index]))
                    throw new ArgumentException($"Duplicate argument '{args[index]}'.");
                switch (args[index])
                {
                    case "--json": break;
                    case "--stop-when-clear": break;
                    case "--deals" when index + 1 < args.Length:
                        deals = ReadInt(args[++index], "--deals", 1, 100_000);
                        break;
                    case "--batch-deals" when index + 1 < args.Length:
                        batchDeals = ReadInt(args[++index], "--batch-deals", 1, 100_000);
                        break;
                    case "--content" when index + 1 < args.Length:
                        content = args[++index];
                        if (!RulesFuzzRunner.ContentNames.Contains(content, StringComparer.Ordinal))
                            throw new ArgumentException($"--content requires one of {string.Join(", ", RulesFuzzRunner.ContentNames)}.");
                        break;
                    case "--entrants" when index + 1 < args.Length:
                        entrants = args[++index].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                        if (entrants.Length < 1 || entrants.Distinct(StringComparer.Ordinal).Count() != entrants.Length
                            || entrants.Any(entrant => !RatingLadder.EntrantOrder.Contains(entrant)))
                            throw new ArgumentException($"--entrants requires at least one distinct of {string.Join(',', RatingLadder.EntrantOrder)}.");
                        break;
                    case "--seeds-per-pairing" when index + 1 < args.Length:
                        seedsPerPairing = ReadInt(args[++index], "--seeds-per-pairing", 1, 1000);
                        break;
                    case "--seed" when index + 1 < args.Length:
                        if (!ulong.TryParse(args[++index], NumberStyles.None, CultureInfo.InvariantCulture, out seed))
                            throw new ArgumentException("--seed requires an unsigned integer.");
                        break;
                    case "--bootstrap" when index + 1 < args.Length:
                        bootstrap = ReadInt(args[++index], "--bootstrap", 0, 10_000);
                        break;
                    case "--action-cap" when index + 1 < args.Length:
                        actionCap = ReadInt(args[++index], "--action-cap", 1, SimulationFixtureDocument.MaximumActionCap);
                        break;
                    case "--workers" when index + 1 < args.Length:
                        workers = ReadInt(args[++index], "--workers", 1, 64);
                        break;
                    case "--verify-replays-every" when index + 1 < args.Length:
                        verifyReplaysEvery = ReadInt(args[++index], "--verify-replays-every", 1, 1000);
                        break;
                    case "--output" when index + 1 < args.Length:
                        destination = args[++index];
                        break;
                    case "--save-games" when index + 1 < args.Length:
                        saveGames = args[++index];
                        break;
                    case "--side" when index + 1 < args.Length:
                        sideText = args[++index];
                        break;
                    case "--target" when index + 1 < args.Length:
                        targetSpecs.Add(ParseTarget(args[++index]));
                        break;
                    case "--guard" when index + 1 < args.Length:
                        guardSpecs.Add(ParseGuard(args[++index]));
                        break;
                    default: throw new ArgumentException($"Unsupported ai-ladder argument '{args[index]}'.");
                }
            }

            if (deals is null && (batchDeals is not null || stopWhenClear))
                throw new ArgumentException("--batch-deals and --stop-when-clear need --deals.");
            if (stopWhenClear && entrants.Length < 2)
                throw new ArgumentException("--stop-when-clear needs at least two entrants; a single entrant has no seat differences to clear.");
            if (deals is not null && seen.Contains("--seeds-per-pairing"))
                throw new ArgumentException("--deals and --seeds-per-pairing are alternatives.");
            if (sideText is not null)
            {
                side = sideText switch
                {
                    "corp" => PlayerSide.Corp,
                    "runner" => PlayerSide.Runner,
                    _ => throw new ArgumentException("--side requires corp or runner."),
                };
                if (targetSpecs.Count == 0 && guardSpecs.Count == 0)
                    throw new ArgumentException("--side needs --target or --guard; a plain ladder has no gate.");
            }
            if (targetSpecs.Count > 0 || guardSpecs.Count > 0)
            {
                if (deals is null)
                    throw new ArgumentException("--target and --guard need --deals; the gate resamples deals.");
                if (entrants.Length != 2)
                    throw new ArgumentException("--target and --guard need exactly two entrants; the gate pairs the earlier entrant as baseline against the later as candidate.");
                gateTargets.AddRange(targetSpecs.Select(spec => new LadderGateTarget(spec.Metric, Direction(spec.Metric, spec.Direction))));
                gateGuards.AddRange(guardSpecs.Select(spec => new LadderGateGuard(spec.Metric, Direction(spec.Metric, spec.Direction), spec.Tolerance)));
            }
            if (content != "developer" && CardDataResource.EmbeddedMode != CardDataResource.OfficialMode)
                throw new ArgumentException("The official ladder needs previously provisioned official content embedded at build time.");
            if (destination is not null)
            {
                if (Directory.Exists(destination) || File.Exists(destination))
                    throw new ArgumentException("--output must name a new directory; existing evidence is never overwritten.");
                Directory.CreateDirectory(destination);
            }
            if (saveGames is not null)
            {
                if (Directory.Exists(saveGames) || File.Exists(saveGames))
                    throw new ArgumentException("--save-games must name a new directory.");
                Directory.CreateDirectory(saveGames);
            }
        }
        catch (Exception exception) when (IsCommandFailure(exception))
        {
            if (json) output.WriteLine(EngineJson.Serialize(new { schemaVersion = 1, status = "invalid", message = exception.Message }));
            else error.WriteLine($"ai-ladder failed: {exception.Message}");
            return 2;
        }

        IReadOnlyList<string> contentIds = RulesFuzzRunner.ContentIds(content);
        var games = new List<LadderGame>();
        var results = new ConcurrentDictionary<string, LadderGameResult>(StringComparer.Ordinal);
        int dealsPlayed = 0;
        bool stoppedEarly = false;
        var verified = new HashSet<string>(StringComparer.Ordinal);
        // The gate's metrics are collected as each game finishes, so no replay is kept past its game;
        // a plain ladder (no --target/--guard) neither collects nor builds a definition for them.
        bool gateRequested = gateTargets.Count > 0 || gateGuards.Count > 0;
        string[] metricNames = gateRequested
            ? [.. gateTargets.Select(target => target.Metric), .. gateGuards.Select(guard => guard.Metric)]
            : [];
        var metricsByGame = new ConcurrentDictionary<string, IReadOnlyDictionary<string, double>>(StringComparer.Ordinal);
        var definitions = new Dictionary<string, FullMatchDefinition>(StringComparer.Ordinal);
        object definitionLock = new();
        void Keep(LadderSavedGame saved)
        {
            if (saveGames is not null) LadderGameArchive.Write(saveGames, saved);
            if (!gateRequested) return;
            FullMatchDefinition definition;
            lock (definitionLock)
            {
                if (!definitions.TryGetValue(saved.Game.ContentId, out FullMatchDefinition? cached))
                    definitions[saved.Game.ContentId] = cached = RulesFuzzRunner.CreateDefinition(saved.Game.ContentId, saved.Game.GameSeed);
                definition = cached;
            }
            metricsByGame[saved.Game.Id] = LadderMetrics.Collect(saved, definition, side, metricNames);
        }
        void Play(IReadOnlyList<LadderGame> batch)
        {
            // A game's place in the whole ladder decides whether it is checked, so batches and workers don't change it.
            foreach ((LadderGame game, int index) in batch.Select((game, index) => (game, games.Count + index)))
                if (index % verifyReplaysEvery == 0) verified.Add(game.Id);
            games.AddRange(batch);
            Parallel.ForEachAsync(batch, new ParallelOptions { MaxDegreeOfParallelism = workers },
                async (game, cancellation) =>
                    results[game.Id] = await RatingLadder.PlayAsync(game, actionCap,
                        saveGames is null && !gateRequested ? null : Keep, verified.Contains(game.Id),
                        cancellation).ConfigureAwait(false))
                .GetAwaiter().GetResult();
        }
        if (deals is not { } budget)
            Play(RatingLadder.Plan(entrants, seedsPerPairing, seed, contentIds));
        else
        {
            int batch = batchDeals ?? budget;
            while (dealsPlayed < budget)
            {
                int size = Math.Min(batch, budget - dealsPlayed);
                Play(RatingLadder.PlanDeals(entrants, size, seed, contentIds, dealsPlayed));
                dealsPlayed += size;
                if (stopWhenClear && dealsPlayed < budget
                    && RatingLadder.IsClear(RatingLadder.Rate(games.Select(game => results[game.Id]).ToArray(), bootstrap, seed, confidence: 0.99)))
                {
                    stoppedEarly = true;
                    break;
                }
            }
        }
        LadderGameResult[] ordered = games.Select(game => results[game.Id]).ToArray();
        LadderReport report = RatingLadder.Rate(ordered, bootstrap, seed);
        string[] byRank = entrants.OrderBy(entrant => RatingLadder.EntrantOrder.ToList().IndexOf(entrant)).ToArray();
        IReadOnlyList<LadderDeckComparison> deckComparisons = deals is not null && entrants.Length == 2
            ? RatingLadder.CompareByDeck(ordered, byRank[0], byRank[1], bootstrap, seed)
            : [];
        IReadOnlyList<LadderPairedComparison> pairedComparisons = deals is not null && entrants.Length == 2
            ? RatingLadder.ComparePaired(ordered, byRank[0], byRank[1], bootstrap, seed)
            : [];
        LadderGateReport? gate = gateRequested
            ? RatingLadder.EvaluateGate(ordered, metricsByGame, entrants[0], entrants[1], side, gateTargets, gateGuards, bootstrap, seed)
            : null;

        string reportJson = EngineJson.Serialize(new
        {
            schemaVersion = 1,
            kind = "ai-rating-ladder",
            status = report.Errors == 0 && report.Separations.All(separation => separation.Separated) ? "separated" : "not-separated",
            content,
            poolVersion = RulesFuzzRunner.PoolVersion(content),
            seed,
            seedsPerPairing = deals is null ? seedsPerPairing : (int?)null,
            deals,
            dealsPlayed = deals is null ? (int?)null : dealsPlayed,
            stoppedEarly,
            pairedComparisons,
            deckComparisons,
            deckWarnings = deckComparisons.Where(comparison => comparison.Warning),
            gate,
            bootstrap,
            actionCap,
            verifyReplaysEvery,
            verifiedGames = ordered.Count(result => verified.Contains(result.Game.Id) || result.Capped),
            entrants,
            games = report.Games,
            capped = report.Capped,
            errors = report.Errors,
            ratings = report.Ratings,
            differences = report.Differences,
            separations = report.Separations,
            pairings = ordered.GroupBy(result => (result.Game.Corp, result.Game.Runner))
                .Select(group => new
                {
                    corp = group.Key.Corp,
                    runner = group.Key.Runner,
                    games = group.Count(),
                    corpScore = group.Sum(result => result.CorpScore),
                    capped = group.Count(result => result.Capped),
                }),
            failures = ordered.Where(result => result.Error is not null)
                .Select(result => new { id = result.Game.Id, seed = result.Game.GameSeed, result.Error }),
            results = ordered.Select(result => new
            {
                id = result.Game.Id,
                contentId = result.Game.ContentId,
                gameSeed = result.Game.GameSeed,
                corp = result.Game.Corp,
                runner = result.Game.Runner,
                corpScore = result.CorpScore,
                capped = result.Capped,
                actions = result.Actions,
                finalStateHash = result.FinalStateHash,
                // Checked as played, or capped: a capped game's replay is always verified.
                verified = verified.Contains(result.Game.Id) || result.Capped,
            }),
        });
        if (destination is not null)
        {
            File.WriteAllText(Path.Combine(destination, "ladder.json"), reportJson);
        }

        if (json)
        {
            output.WriteLine(reportJson);
        }
        else
        {
            output.WriteLine($"ai-ladder content={content} games={report.Games} capped={report.Capped} errors={report.Errors}");
            foreach (LadderRating rating in report.Ratings)
            {
                output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{rating.Side,-6} {rating.Entrant,-9} elo={rating.Elo,7:F0} 95%=[{rating.Lower:F0}, {rating.Upper:F0}] score={rating.ScoreRate:P0} games={rating.Games}"));
            }
            foreach (LadderDifference difference in report.Differences)
            {
                output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{difference.Side,-6} {difference.Stronger} - {difference.Weaker} = {difference.Elo:F0} 95%=[{difference.Lower:F0}, {difference.Upper:F0}]"));
            }
            foreach (LadderSeparation separation in report.Separations)
                output.WriteLine($"{separation.Side} order {string.Join(" < ", separation.Order)} separated={separation.Separated.ToString().ToLowerInvariant()}");
            if (deals is not null)
                output.WriteLine($"pool={RulesFuzzRunner.PoolVersion(content)} deals={dealsPlayed}/{deals} stopped-early={stoppedEarly.ToString().ToLowerInvariant()}");
            foreach (LadderPairedComparison paired in pairedComparisons)
                output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"paired {paired.Side,-6} {paired.Candidate}-{paired.Baseline} score={paired.ScoreDifference:+0.0000;-0.0000} 95%=[{paired.Lower:+0.0000;-0.0000}, {paired.Upper:+0.0000;-0.0000}] deals={paired.Deals} changed={paired.ChangedDeals} results-changed={paired.ResultChangedDeals} clear={paired.Clear.ToString().ToLowerInvariant()}"));
            foreach (LadderDeckComparison deck in deckComparisons)
                output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"deck {deck.Side,-6} {deck.ContentId} {deck.Candidate}-{deck.Baseline} score={deck.ScoreDifference:+0.00;-0.00} 95%=[{deck.Lower:+0.00;-0.00}, {deck.Upper:+0.00;-0.00}] deals={deck.Deals}{(deck.Warning ? " WARNING" : "")}"));
            if (gate is not null)
            {
                output.WriteLine($"gate side={gate.Side.ToString().ToLowerInvariant()} status={(gate.Passed ? "pass" : "fail")}");
                foreach (LadderGateMetric metric in gate.Metrics)
                {
                    string moved = metric.IsTarget
                        ? $" changed={metric.ChangedDeals}"
                        : string.Create(CultureInfo.InvariantCulture, $" tolerance={metric.Tolerance!.Value:0.0000}");
                    output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                        $"  {(metric.IsTarget ? "target" : "guard"),-6} {metric.Metric,-28} baseline={metric.BaselineMean,8:0.0000} candidate={metric.CandidateMean,8:0.0000} diff={metric.Difference:+0.0000;-0.0000;0.0000} 95%=[{metric.Lower:+0.0000;-0.0000;0.0000}, {metric.Upper:+0.0000;-0.0000;0.0000}]{moved} deals={metric.Deals} {(metric.Passed ? "pass" : "fail")}"));
                }
            }
        }

        return report.Errors == 0 && report.Separations.All(separation => separation.Separated) && (gate is null || gate.Passed) ? 0 : 1;

        static int ReadInt(string text, string name, int minimum, int maximum) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value >= minimum && value <= maximum
                ? value
                : throw new ArgumentException($"{name} requires an integer from {minimum} to {maximum}.");

        static (string Metric, LadderMetricDirection? Direction) ParseTarget(string spec)
        {
            (string metric, LadderMetricDirection? direction) = SplitDirection(spec);
            return (ValidateMetric(metric), direction);
        }

        static (string Metric, LadderMetricDirection? Direction, double Tolerance) ParseGuard(string spec)
        {
            (string body, LadderMetricDirection? direction) = SplitDirection(spec);
            int equals = body.IndexOf('=');
            if (equals <= 0 || equals == body.Length - 1)
                throw new ArgumentException("--guard requires <metric>=<tolerance>[:higher|:lower], for example --guard rd-steals=0.05.");
            string metric = ValidateMetric(body[..equals]);
            if (!double.TryParse(body[(equals + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out double tolerance)
                || !double.IsFinite(tolerance) || tolerance < 0)
                throw new ArgumentException($"--guard '{spec}': the tolerance must be a finite number of 0 or more.");
            return (metric, direction, tolerance);
        }

        /// <summary>Splits a trailing <c>:higher</c>/<c>:lower</c> direction from the rest of a target or guard spec.</summary>
        static (string Body, LadderMetricDirection? Direction) SplitDirection(string spec)
        {
            int colon = spec.LastIndexOf(':');
            if (colon > 0 && spec[(colon + 1)..] is "higher" or "lower")
                return (spec[..colon], spec[(colon + 1)..] == "higher" ? LadderMetricDirection.Higher : LadderMetricDirection.Lower);
            return (spec, null);
        }

        static string ValidateMetric(string metric) => LadderMetrics.IsKnownMetric(metric)
            ? metric
            : throw new ArgumentException(
                $"Unknown ladder metric '{metric}'. Known metrics: {string.Join(", ", LadderMetrics.Fixed)}, lint:<oddity-lint-id> or use:<card-title>.");

        /// <summary>The explicit direction, or the metric's default for the evaluated seat.</summary>
        LadderMetricDirection Direction(string metric, LadderMetricDirection? named) =>
            named ?? LadderMetrics.DefaultDirection(metric, side)
                ?? throw new ArgumentException($"Metric '{metric}' has no default direction; name :higher or :lower.");
    }
}
