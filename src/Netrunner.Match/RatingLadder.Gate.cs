using Netrunner.Core;

namespace Netrunner.Match;

/// <summary>One gate target: a metric and the direction whose improvement the batch is aiming for.</summary>
public sealed record LadderGateTarget(string Metric, LadderMetricDirection Direction);

/// <summary>One gate guard: a metric, its regression direction, and the tolerance a regression may reach without failing.</summary>
public sealed record LadderGateGuard(string Metric, LadderMetricDirection Direction, double Tolerance);

/// <summary>
/// One metric's paired, deal-resampled comparison of a candidate against a baseline on one side: per
/// deal the candidate's mean less the baseline's over the evaluated side's games, resampled over the
/// deals as <see cref="ComparePaired"/> resamples them. A target passes when the whole interval sits on
/// the improvement side of zero and at least one deal moved the metric; a guard passes while the whole
/// interval stays within its tolerance of no regression.
/// </summary>
public sealed record LadderGateMetric(string Metric, PlayerSide Side, string Baseline, string Candidate, int Deals, int ChangedDeals,
    double BaselineMean, double CandidateMean, double Difference, double Lower, double Upper, LadderMetricDirection Direction,
    double? Tolerance, bool IsTarget, bool Passed);

/// <summary>A gate's verdict over one side's targets and guards: passed when every one of them passed.</summary>
public sealed record LadderGateReport(PlayerSide Side, string Baseline, string Candidate, bool Passed,
    IReadOnlyList<LadderGateMetric> Metrics);

public static partial class RatingLadder
{
    /// <summary>
    /// Bot plan N2: the paired, deal-resampled gate evaluation behind <c>ai-ladder --target/--guard</c>.
    /// Entrant 0 is the baseline and entrant 1 the candidate, as in <see cref="ComparePaired"/>; for every
    /// requested metric the per-deal paired difference of the evaluated side's games is resampled over
    /// the deals with the same deterministic stream, and a target passes on a clear improvement that moved
    /// at least one deal while a guard passes while its regression stays within its tolerance.
    /// </summary>
    /// <param name="results">The ladder's games, with their deals; games without a result or a metric entry are left out.</param>
    /// <param name="metricsByGame">Each finished game's collected metrics, keyed by game ID.</param>
    /// <param name="side">The seat whose games the metrics measure.</param>
    /// <param name="targets">The batch's target metrics, in request order.</param>
    /// <param name="guards">The batch's guard metrics, in request order.</param>
    public static LadderGateReport EvaluateGate(IReadOnlyList<LadderGameResult> results,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> metricsByGame, string baseline, string candidate, PlayerSide side,
        IReadOnlyList<LadderGateTarget> targets, IReadOnlyList<LadderGateGuard> guards, int bootstrap = 200, ulong bootstrapSeed = 1,
        double confidence = 0.95)
    {
        ArgumentNullException.ThrowIfNull(results);
        ArgumentNullException.ThrowIfNull(metricsByGame);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(guards);
        ArgumentOutOfRangeException.ThrowIfNegative(bootstrap);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(confidence, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(confidence, 1);
        if (string.Equals(baseline, candidate, StringComparison.Ordinal))
            throw new ArgumentException("The gate's baseline and candidate must be different entrants.", nameof(baseline));
        if (targets.Count == 0 && guards.Count == 0)
            throw new ArgumentException("A gate needs at least one target or guard.", nameof(targets));

        double tail = (1 - confidence) / 2;
        LadderGameResult[] scored = results.Where(result => result.Error is null && result.Game.Deal >= 0
            && metricsByGame.ContainsKey(result.Game.Id)).ToArray();
        var random = new DeterministicRandom(bootstrapSeed);
        var metrics = new List<LadderGateMetric>(targets.Count + guards.Count);
        foreach (LadderGateTarget target in targets)
            metrics.Add(Evaluate(target.Metric, side, baseline, candidate, scored, metricsByGame, target.Direction, null, true,
                random, tail, bootstrap));
        foreach (LadderGateGuard guard in guards)
            metrics.Add(Evaluate(guard.Metric, side, baseline, candidate, scored, metricsByGame, guard.Direction, guard.Tolerance, false,
                random, tail, bootstrap));
        return new LadderGateReport(side, baseline, candidate, metrics.All(metric => metric.Passed), metrics);
    }

    /// <summary>One metric's paired difference over the deals, its deal bootstrap, and its pass rule.</summary>
    private static LadderGateMetric Evaluate(string metric, PlayerSide side, string baseline, string candidate,
        LadderGameResult[] scored, IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> metricsByGame,
        LadderMetricDirection direction, double? tolerance, bool isTarget, DeterministicRandom random, double tail, int bootstrap)
    {
        if (tolerance is { } value && value < 0)
            throw new ArgumentOutOfRangeException(nameof(tolerance), "A guard's tolerance must not be negative.");

        // Per deal, the candidate's mean less the baseline's over the evaluated side's games; deals
        // without both sides' games are left out, as ComparePaired's deal differences leave them out.
        double baselineTotal = 0, candidateTotal = 0;
        var differences = new List<double>();
        int changed = 0;
        foreach (IGrouping<int, LadderGameResult> deal in scored.GroupBy(result => result.Game.Deal).OrderBy(group => group.Key))
        {
            double[] Seat(string entrant) => deal.Where(result => (side == PlayerSide.Corp ? result.Game.Corp : result.Game.Runner) == entrant)
                .Select(result => metricsByGame[result.Game.Id][metric]).ToArray();
            double[] mine = Seat(candidate);
            double[] theirs = Seat(baseline);
            if (mine.Length == 0 || theirs.Length == 0) continue;
            double candidateMean = mine.Average();
            double baselineMean = theirs.Average();
            double difference = candidateMean - baselineMean;
            differences.Add(difference);
            candidateTotal += candidateMean;
            baselineTotal += baselineMean;
            if (Math.Abs(difference) > 1e-9) changed++;
        }
        if (differences.Count == 0)
            throw new ArgumentException($"The gate metric '{metric}' has no paired {side} games in any deal.", nameof(scored));

        int deals = differences.Count;
        double mean = differences.Average();
        var draws = new List<double>(bootstrap);
        for (int iteration = 0; iteration < bootstrap; iteration++)
        {
            double sum = 0;
            for (int index = 0; index < differences.Count; index++) sum += differences[random.NextInt(differences.Count)];
            draws.Add(sum / differences.Count);
        }
        draws.Sort();
        double lower = draws.Count == 0 ? mean : Percentile(draws, tail);
        double upper = draws.Count == 0 ? mean : Percentile(draws, 1 - tail);

        bool passed = isTarget
            ? changed > 0 && (direction == LadderMetricDirection.Higher ? lower > 0 : upper < 0)
            : direction == LadderMetricDirection.Higher ? lower >= -tolerance!.Value : upper <= tolerance!.Value;
        return new LadderGateMetric(metric, side, baseline, candidate, deals, changed, baselineTotal / deals, candidateTotal / deals,
            mean, lower, upper, direction, tolerance, isTarget, passed);
    }
}
