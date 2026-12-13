using Netrunner.Cards;
using Netrunner.Core;
using Xunit;

namespace Netrunner.Match.Tests;

/// <summary>
/// Bot plan N2: the ladder's paired target/guard gate. The gate's pass rules are judged on synthetic
/// paired deals; the metric collector is judged on real developer games, and on the recorded official
/// playtest games where the steal and use attributions need agendas and abilities.
/// </summary>
public sealed class LadderMetricsTests
{
    [Fact]
    public void AHigherTargetPassesWhenEveryResampledDealDifferenceIsPositive()
    {
        LadderGameResult[] results = PairedResults(40);
        Dictionary<string, IReadOnlyDictionary<string, double>> metrics = MetricsFor(results, PlayerSide.Corp, "easy", "standard",
            ("score", _ => 0.4, _ => 0.5));

        LadderGateReport gate = RatingLadder.EvaluateGate(results, metrics, "easy", "standard", PlayerSide.Corp,
            [new LadderGateTarget("score", LadderMetricDirection.Higher)], [], bootstrap: 100, bootstrapSeed: 3);

        LadderGateMetric metric = Assert.Single(gate.Metrics);
        Assert.True(metric.IsTarget);
        Assert.True(metric.Passed);
        Assert.True(gate.Passed);
        Assert.Equal(("easy", "standard"), (metric.Baseline, metric.Candidate));
        Assert.Equal(40, metric.Deals);
        Assert.Equal(40, metric.ChangedDeals);
        Assert.Equal(0.4, metric.BaselineMean, 6);
        Assert.Equal(0.5, metric.CandidateMean, 6);
        Assert.Equal(0.1, metric.Difference, 6);
        // A constant difference resamples to itself: the whole interval sits at +0.1.
        Assert.Equal(0.1, metric.Lower, 6);
        Assert.Equal(0.1, metric.Upper, 6);
    }

    [Fact]
    public void ALowerTargetPassesWhenTheResampledDifferenceIsClearlyNegative()
    {
        LadderGameResult[] results = PairedResults(40);
        Dictionary<string, IReadOnlyDictionary<string, double>> metrics = MetricsFor(results, PlayerSide.Corp, "easy", "standard",
            ("turns", _ => 12, _ => 11));

        LadderGateReport gate = RatingLadder.EvaluateGate(results, metrics, "easy", "standard", PlayerSide.Corp,
            [new LadderGateTarget("turns", LadderMetricDirection.Lower)], [], bootstrap: 100, bootstrapSeed: 3);

        LadderGateMetric metric = Assert.Single(gate.Metrics);
        Assert.True(metric.Passed);
        Assert.Equal(-1, metric.Difference, 6);
        Assert.Equal(-1, metric.Upper, 6);
        Assert.True(gate.Passed);
    }

    [Fact]
    public void ATargetFailsWhenNoDealChanged()
    {
        LadderGameResult[] results = PairedResults(40);
        Dictionary<string, IReadOnlyDictionary<string, double>> metrics = MetricsFor(results, PlayerSide.Corp, "easy", "standard",
            ("score", _ => 0.5, _ => 0.5));

        LadderGateReport gate = RatingLadder.EvaluateGate(results, metrics, "easy", "standard", PlayerSide.Corp,
            [new LadderGateTarget("score", LadderMetricDirection.Higher)], [], bootstrap: 100, bootstrapSeed: 3);

        LadderGateMetric metric = Assert.Single(gate.Metrics);
        Assert.Equal(0, metric.ChangedDeals);
        Assert.Equal(0, metric.Difference, 6);
        Assert.False(metric.Passed);
        Assert.False(gate.Passed);
    }

    [Fact]
    public void ATargetFailsWhenTheIntervalCoversZero()
    {
        // The candidate is better on even deals and worse on odd ones: the paired difference averages
        // zero and its resampled interval covers zero, so the target is not clear.
        LadderGameResult[] results = PairedResults(40);
        Dictionary<string, IReadOnlyDictionary<string, double>> metrics = MetricsFor(results, PlayerSide.Corp, "easy", "standard",
            ("score", deal => deal % 2 == 0 ? 0.3 : 0.7, _ => 0.5));

        LadderGateReport gate = RatingLadder.EvaluateGate(results, metrics, "easy", "standard", PlayerSide.Corp,
            [new LadderGateTarget("score", LadderMetricDirection.Higher)], [], bootstrap: 200, bootstrapSeed: 5);

        LadderGateMetric metric = Assert.Single(gate.Metrics);
        Assert.Equal(40, metric.ChangedDeals);
        Assert.Equal(0, metric.Difference, 6);
        Assert.True(metric.Lower < 0, $"[{metric.Lower}, {metric.Upper}]");
        Assert.True(metric.Upper > 0, $"[{metric.Lower}, {metric.Upper}]");
        Assert.False(metric.Passed);
    }

    [Fact]
    public void AGuardPassesWhileItsRegressionStaysWithinTolerance()
    {
        LadderGameResult[] results = PairedResults(40);
        Dictionary<string, IReadOnlyDictionary<string, double>> metrics = MetricsFor(results, PlayerSide.Corp, "easy", "standard",
            ("score", _ => 0.5, _ => 0.48));

        LadderGateReport gate = RatingLadder.EvaluateGate(results, metrics, "easy", "standard", PlayerSide.Corp, [],
            [new LadderGateGuard("score", LadderMetricDirection.Higher, 0.05)], bootstrap: 100, bootstrapSeed: 3);

        LadderGateMetric metric = Assert.Single(gate.Metrics);
        Assert.False(metric.IsTarget);
        Assert.Equal(-0.02, metric.Difference, 6);
        Assert.True(metric.Passed);
        Assert.True(gate.Passed);
    }

    /// <summary>
    /// The tolerance boundary is inclusive: a regression exactly at the tolerance passes, one beyond it
    /// fails. The values are binary-exact so the boundary is not a rounding artefact.
    /// </summary>
    [Theory]
    [InlineData(LadderMetricDirection.Higher, -0.25, true)]
    [InlineData(LadderMetricDirection.Higher, -0.3125, false)]
    [InlineData(LadderMetricDirection.Lower, 0.25, true)]
    [InlineData(LadderMetricDirection.Lower, 0.3125, false)]
    public void AGuardToleranceBoundaryIsInclusive(LadderMetricDirection direction, double difference, bool passed)
    {
        LadderGameResult[] results = PairedResults(40);
        Dictionary<string, IReadOnlyDictionary<string, double>> metrics = MetricsFor(results, PlayerSide.Corp, "easy", "standard",
            ("score", _ => 0.5, _ => 0.5 + difference));

        LadderGateReport gate = RatingLadder.EvaluateGate(results, metrics, "easy", "standard", PlayerSide.Corp, [],
            [new LadderGateGuard("score", direction, 0.25)], bootstrap: 100, bootstrapSeed: 3);

        LadderGateMetric metric = Assert.Single(gate.Metrics);
        Assert.Equal(difference, metric.Difference, 9);
        Assert.Equal(passed, metric.Passed);
        Assert.Equal(passed, gate.Passed);
    }

    [Fact]
    public void TheGatePassesOnlyWhenEveryTargetAndGuardPass()
    {
        LadderGameResult[] results = PairedResults(40);
        Dictionary<string, IReadOnlyDictionary<string, double>> metrics = MetricsFor(results, PlayerSide.Corp, "easy", "standard",
            ("score", _ => 0.4, _ => 0.5),
            ("rd-steals", _ => 0.3, _ => 0.5));
        LadderGateTarget target = new("score", LadderMetricDirection.Higher);
        LadderGateGuard brokenGuard = new("rd-steals", LadderMetricDirection.Lower, 0.05);

        LadderGateReport broken = RatingLadder.EvaluateGate(results, metrics, "easy", "standard", PlayerSide.Corp,
            [target], [brokenGuard], bootstrap: 100, bootstrapSeed: 3);
        Assert.Equal(2, broken.Metrics.Count);
        Assert.True(broken.Metrics[0].Passed);
        Assert.False(broken.Metrics[1].Passed);
        Assert.False(broken.Passed);

        LadderGateReport held = RatingLadder.EvaluateGate(results, metrics, "easy", "standard", PlayerSide.Corp,
            [target], [new LadderGateGuard("score", LadderMetricDirection.Higher, 0.05)], bootstrap: 100, bootstrapSeed: 3);
        Assert.True(held.Passed);
    }

    [Fact]
    public void DealLuckCancelsInThePairedDifference()
    {
        // Both sides share each deal's luck; the candidate is 0.1 better on every deal, so the paired
        // difference is clear even though the raw means swing with the deals.
        LadderGameResult[] results = PairedResults(40);
        Dictionary<string, IReadOnlyDictionary<string, double>> metrics = MetricsFor(results, PlayerSide.Runner, "easy", "standard",
            ("score", deal => deal % 2 == 0 ? 0.2 : 0.8, deal => deal % 2 == 0 ? 0.3 : 0.9));

        LadderGateReport gate = RatingLadder.EvaluateGate(results, metrics, "easy", "standard", PlayerSide.Runner,
            [new LadderGateTarget("score", LadderMetricDirection.Higher)], [], bootstrap: 100, bootstrapSeed: 3);

        LadderGateMetric metric = Assert.Single(gate.Metrics);
        Assert.Equal(0.5, metric.BaselineMean, 6);
        Assert.Equal(0.6, metric.CandidateMean, 6);
        Assert.Equal(0.1, metric.Difference, 6);
        Assert.True(metric.Passed);
    }

    [Fact]
    public void TheGateIsDeterministicForASeed()
    {
        LadderGameResult[] results = PairedResults(20);
        Dictionary<string, IReadOnlyDictionary<string, double>> metrics = MetricsFor(results, PlayerSide.Corp, "easy", "standard",
            ("score", deal => deal % 3 == 0 ? 0.2 : 0.6, deal => deal % 3 == 0 ? 0.35 : 0.55));
        LadderGateTarget target = new("score", LadderMetricDirection.Higher);

        LadderGateReport first = RatingLadder.EvaluateGate(results, metrics, "easy", "standard", PlayerSide.Corp,
            [target], [], bootstrap: 100, bootstrapSeed: 9);
        LadderGateReport second = RatingLadder.EvaluateGate(results, metrics, "easy", "standard", PlayerSide.Corp,
            [target], [], bootstrap: 100, bootstrapSeed: 9);
        Assert.Equal(first.Passed, second.Passed);
        Assert.Equal(first.Metrics, second.Metrics);
    }

    [Fact]
    public void EvaluateGateRejectsAMetricWithoutPairedGames()
    {
        LadderGameResult[] results = PairedResults(4);
        // Only the baseline's games carry metrics: no deal pairs a candidate against a baseline.
        Dictionary<string, IReadOnlyDictionary<string, double>> metrics = MetricsFor(results, PlayerSide.Corp, "easy", "standard",
            ("score", _ => 0.5, _ => 0.5));
        foreach (LadderGameResult result in results.Where(result => result.Game.Corp == "standard"))
            metrics.Remove(result.Game.Id);

        Assert.Throws<ArgumentException>(() => RatingLadder.EvaluateGate(results, metrics, "easy", "standard", PlayerSide.Corp,
            [new LadderGateTarget("score", LadderMetricDirection.Higher)], [], bootstrap: 10));
    }

    [Fact]
    public void EvaluateGateRejectsAnEmptyGateAndOneEntrantTwice()
    {
        LadderGameResult[] results = PairedResults(4);
        Dictionary<string, IReadOnlyDictionary<string, double>> metrics = MetricsFor(results, PlayerSide.Corp, "easy", "standard",
            ("score", _ => 0.5, _ => 0.5));

        Assert.Throws<ArgumentException>(() => RatingLadder.EvaluateGate(results, metrics, "easy", "standard", PlayerSide.Corp,
            [], [], bootstrap: 10));
        Assert.Throws<ArgumentException>(() => RatingLadder.EvaluateGate(results, metrics, "easy", "easy", PlayerSide.Corp,
            [new LadderGateTarget("score", LadderMetricDirection.Higher)], [], bootstrap: 10));
    }

    [Fact]
    public async Task DeveloperGameMetricsMatchTheGame()
    {
        LadderGame game = RatingLadder.Plan(["random", "contract"], 1, 11, [RulesFuzzRunner.DeveloperContentId])
            .First(candidate => candidate.Corp == "contract" && candidate.Runner == "random");

        LadderSavedGame? saved = null;
        LadderGameResult result = await RatingLadder.PlayAsync(game, RatingLadder.DefaultActionCap, entry => saved = entry);

        Assert.Null(result.Error);
        Assert.NotNull(saved);
        FullMatchDefinition definition = RulesFuzzRunner.CreateDefinition(game.ContentId, game.GameSeed);
        string[] metrics =
        [
            .. LadderMetrics.Fixed,
            "lint:agenda-stolen-from-remote",
            "lint:runner-banks-credits",
            "use:Buzzsaw",
            "use:Cleaver",
            "use:Overclock",
            "use:Palisade",
            "use:Nico Campaign",
        ];
        IReadOnlyDictionary<string, double> corp = LadderMetrics.Collect(saved, definition, PlayerSide.Corp, metrics);
        IReadOnlyDictionary<string, double> runner = LadderMetrics.Collect(saved, definition, PlayerSide.Runner, metrics);

        // The score mirrors the saved result, per side.
        Assert.Equal(result.CorpScore, corp["score"]);
        Assert.Equal(1 - result.CorpScore, runner["score"]);
        foreach (IReadOnlyDictionary<string, double> side in new[] { corp, runner })
        {
            // The developer decks hold no agendas: nothing is stolen or scored, and the central sum
            // is the sum of its parts.
            Assert.Equal(0, side["hq-steals"] + side["rd-steals"] + side["remote-steals"] + side["archives-steals"]);
            Assert.Equal(side["hq-steals"] + side["rd-steals"] + side["archives-steals"], side["central-steals"]);
            Assert.Equal(0, side["agendas-scored"]);
            Assert.True(side["turns"] >= 1);
        }
        // The lint counts agree with the oddity lints themselves, for the evaluated side.
        IReadOnlyList<OddityFinding> findings = OddityLints.Run(saved, definition);
        foreach (string lintId in new[] { "agenda-stolen-from-remote", "runner-banks-credits" })
        {
            Assert.Equal(findings.Count(finding => finding.LintId == lintId && finding.Side == PlayerSide.Corp), corp["lint:" + lintId]);
            Assert.Equal(findings.Count(finding => finding.LintId == lintId && finding.Side == PlayerSide.Runner), runner["lint:" + lintId]);
        }
        // The use counts are deterministic, and only the evaluated side's actions count toward them:
        // this game's Corp rezzed Nico Campaign (installs of it are not uses), and the Runner installed
        // Cleaver and played Overclock.
        Assert.True(corp["use:Nico Campaign"] >= 1, $"use:Nico Campaign={corp["use:Nico Campaign"]}");
        Assert.True(runner["use:Cleaver"] >= 1, $"use:Cleaver={runner["use:Cleaver"]}");
        Assert.True(runner["use:Overclock"] >= 1, $"use:Overclock={runner["use:Overclock"]}");
        Assert.Equal(corp, LadderMetrics.Collect(saved, definition, PlayerSide.Corp, metrics));
        Assert.Equal(runner, LadderMetrics.Collect(saved, definition, PlayerSide.Runner, metrics));
    }

    /// <summary>
    /// The review of #136's game, recorded on official content: every agenda point the Runner stole is
    /// attributed to the server the run attacked, so the per-server steals add up to the Runner's final
    /// agenda points, and the remote steal the lints found (Send a Message, 2 points) is among them.
    /// </summary>
    [Fact]
    public void StealsAreAttributedToTheServerTheyWereStolenFrom()
    {
        if (CardDataResource.EmbeddedMode != CardDataResource.OfficialMode) return;
        const string content = "gateway-discretion-advised~gateway-stolen-goods";
        const ulong seed = 18095256415510229748UL;
        FullMatchDefinition definition = RulesFuzzRunner.CreateDefinition(content, seed);
        ReplayArtifact replay = EngineJson.Deserialize<ReplayArtifact>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,
            "..", "..", "..", "Fixtures", "playtest-agenda-swap-replay.json")), definition.Behavior, definition.Runtime);
        LadderSavedGame saved = new(new LadderGame("playtest-agenda-swap", content, seed, "playtest-corp", "playtest-runner"),
            0.5, false, replay);

        GameState state = replay.InitialSnapshot.ToState();
        foreach (ReplayAction recorded in replay.Actions)
        {
            ApplyResult applied = GameEngine.Apply(state, recorded.Submission, definition.Behavior, definition.Runtime);
            if (!applied.Accepted) break;
            state = applied.State;
        }
        int runnerPoints = state.Players.Single(player => player.Side == PlayerSide.Runner).AgendaPoints;

        IReadOnlyDictionary<string, double> runner = LadderMetrics.Collect(saved, definition, PlayerSide.Runner,
            ["hq-steals", "rd-steals", "archives-steals", "remote-steals", "central-steals"]);
        double attributed = runner["hq-steals"] + runner["rd-steals"] + runner["archives-steals"] + runner["remote-steals"];
        Assert.Equal(runnerPoints, attributed);
        Assert.Equal(runner["hq-steals"] + runner["rd-steals"] + runner["archives-steals"], runner["central-steals"]);
        // Send a Message (2 points) was stolen from a remote at sequence 131.
        Assert.True(runner["remote-steals"] >= 2, $"remote-steals={runner["remote-steals"]}");
    }

    /// <summary>
    /// The recorded Nico Campaign rez game: the Corp's rez of its own card is a meaningful use of it,
    /// counted for the side that acted, and a card the side never touched is not.
    /// </summary>
    [Fact]
    public void UseMetricsCountRealUsesOfACard()
    {
        if (CardDataResource.EmbeddedMode != CardDataResource.OfficialMode) return;
        const string content = "gateway-discretion-advised~gateway-stolen-goods";
        const ulong seed = 16353449718733399204UL;
        FullMatchDefinition definition = RulesFuzzRunner.CreateDefinition(content, seed);
        ReplayArtifact replay = EngineJson.Deserialize<ReplayArtifact>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,
            "..", "..", "..", "Fixtures", "playtest-nico-rez-replay.json")), definition.Behavior, definition.Runtime);
        LadderSavedGame saved = new(new LadderGame("playtest-nico-rez", content, seed, "playtest-corp", "playtest-runner"),
            0.5, false, replay);

        IReadOnlyDictionary<string, double> corp = LadderMetrics.Collect(saved, definition, PlayerSide.Corp,
            ["use:Nico Campaign", "use:Palisade"]);
        IReadOnlyDictionary<string, double> runner = LadderMetrics.Collect(saved, definition, PlayerSide.Runner,
            ["use:Nico Campaign", "use:Palisade"]);

        // The fixture is the Corp's rez of Nico Campaign; the Runner never uses either card.
        Assert.True(corp["use:Nico Campaign"] >= 1, $"use:Nico Campaign={corp["use:Nico Campaign"]}");
        Assert.Equal(0, runner["use:Nico Campaign"] + runner["use:Palisade"]);
    }

    /// <summary>Four games per deal: every entrant pairing on the deal's seed, as <c>PlanDeals</c> plans them.</summary>
    private static LadderGameResult[] PairedResults(int deals, string baseline = "easy", string candidate = "standard")
    {
        var results = new List<LadderGameResult>();
        for (int deal = 0; deal < deals; deal++)
            foreach (string corp in new[] { baseline, candidate })
                foreach (string runner in new[] { baseline, candidate })
                    results.Add(new LadderGameResult(new LadderGame($"{corp}-vs-{runner}-{deal:D3}", "box", (ulong)deal, corp, runner, deal),
                        0.5, false, 100, null));
        return results.ToArray();
    }

    /// <summary>Per-game metric values for one side: the evaluated seat's entrant decides which curve the game takes.</summary>
    private static Dictionary<string, IReadOnlyDictionary<string, double>> MetricsFor(LadderGameResult[] results, PlayerSide side,
        string baseline, string candidate, params (string Metric, Func<int, double> Baseline, Func<int, double> Candidate)[] metrics)
    {
        var byGame = new Dictionary<string, IReadOnlyDictionary<string, double>>(StringComparer.Ordinal);
        foreach (LadderGameResult result in results)
        {
            string seat = side == PlayerSide.Corp ? result.Game.Corp : result.Game.Runner;
            var values = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach ((string metric, Func<int, double> baselineValue, Func<int, double> candidateValue) in metrics)
                values[metric] = seat == candidate ? candidateValue(result.Game.Deal) : baselineValue(result.Game.Deal);
            byGame[result.Game.Id] = values;
        }
        return byGame;
    }
}
