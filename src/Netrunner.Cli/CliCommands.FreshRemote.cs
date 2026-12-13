using System.Globalization;
using Netrunner.Core;
using Netrunner.Match;

namespace Netrunner.Cli;

public static partial class CliCommands
{
    /// <summary>
    /// ai-fresh-remote &lt;games-directory&gt; [--workers 1..64] [--examples N] [--json]. A read-only audit of fresh
    /// unadvanced remote opportunities: it replays the games saved by <c>ai-ladder --save-games</c> and, at the first Runner
    /// action decision of the turn after the Corp rooted a card in a remote, measures whether that card was still face-down
    /// and unadvanced, whether the Runner could have checked it (the run model says it can get in for at most half its
    /// credits, not lethally, with a grip of 3 or more), and whether the Runner ran that server during the turn. The
    /// ground-truth agenda and steal facts are for the table only. <c>--examples N</c> (default 5) caps the missed
    /// affordable checks listed. Exit 0 on success, 2 for invalid arguments or games this build can't replay.
    /// </summary>
    private static int RunAiFreshRemote(string[] args, TextWriter output, TextWriter error)
    {
        bool json = args.Contains("--json", StringComparer.Ordinal);
        string directory;
        int workers = 1;
        int examples = 5;
        try
        {
            if (args.Length < 2 || args[1].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException("ai-fresh-remote requires a directory of saved ladder games.");
            directory = Path.GetFullPath(args[1]);
            if (!Directory.Exists(directory)) throw new DirectoryNotFoundException($"Games directory does not exist: {directory}");
            for (int index = 2; index < args.Length; index++)
            {
                switch (args[index])
                {
                    case "--json": break;
                    case "--workers" when index + 1 < args.Length:
                        workers = ReadInt(args[++index], "--workers", 1, 64);
                        break;
                    case "--examples" when index + 1 < args.Length:
                        examples = ReadInt(args[++index], "--examples", 0, 10_000);
                        break;
                    default: throw new ArgumentException($"Unsupported ai-fresh-remote argument '{args[index]}'.");
                }
            }
        }
        catch (Exception exception) when (IsCommandFailure(exception))
        {
            if (json) output.WriteLine(EngineJson.Serialize(new { schemaVersion = 1, status = "invalid", message = exception.Message }));
            else error.WriteLine($"ai-fresh-remote failed: {exception.Message}");
            return 2;
        }

        IReadOnlyList<(LadderSavedGame Game, FullMatchDefinition Definition)> saved;
        try
        {
            saved = LadderGameArchive.ReadAll(directory, workers);
        }
        catch (Exception exception) when (IsReplayFailure(exception))
        {
            // Games saved under another behavior catalog (cards changed since), or official content this build hasn't
            // provisioned, can't be replayed.
            string message = (exception.InnerException ?? exception).Message;
            if (json) output.WriteLine(EngineJson.Serialize(new { schemaVersion = 1, status = "invalid", message }));
            else error.WriteLine($"ai-fresh-remote failed: the saved games can't be replayed with this build: {message}");
            return 2;
        }

        FreshRemoteReport report = RunnerFreshRemoteAudit.Audit(saved, workers);
        if (json)
        {
            output.WriteLine(EngineJson.Serialize(new
            {
                schemaVersion = 1,
                status = "ok",
                directory,
                games = report.Games,
                opportunities = report.Opportunities,
                @checked = report.Checked,
                checkRate = Math.Round(Rate(report.Checked, report.Opportunities), 4),
                agendas = report.Agendas,
                agendasChecked = report.AgendasChecked,
                agendasStolen = report.AgendasStolen,
                bare = new
                {
                    all = JsonBucket(report.BareAll),
                    affordable = JsonBucket(report.BareAffordable),
                },
                iced = new
                {
                    all = JsonBucket(report.IcedAll),
                    affordable = JsonBucket(report.IcedAffordable),
                },
                runnerDecks = report.ByRunnerDeck.Select(deck => new
                {
                    deck.RunnerDeck,
                    deck.Opportunities,
                    deck.Checked,
                    deck.Affordable,
                    deck.AffordableChecked,
                }),
                examples = report.MissedAffordable.Take(examples).Select(opportunity => new
                {
                    opportunity.GameId,
                    opportunity.Sequence,
                    opportunity.RunnerDeck,
                    opportunity.CorpDeck,
                    opportunity.Server,
                    opportunity.IceCount,
                    opportunity.RunnerCredits,
                    opportunity.Grip,
                    opportunity.IsAgenda,
                }),
            }));
            return 0;
        }

        output.WriteLine($"ai-fresh-remote directory={directory} games={report.Games}");
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"opportunities={report.Opportunities} checked={report.Checked} check-rate={Rate(report.Checked, report.Opportunities):0.###} "
            + $"agendas={report.Agendas} agendas-checked={report.AgendasChecked} agendas-stolen={report.AgendasStolen}"));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"bare all={Split(report.BareAll)} affordable={Split(report.BareAffordable)}"));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"iced all={Split(report.IcedAll)} affordable={Split(report.IcedAffordable)}"));
        foreach (FreshRemoteDeckRow deck in report.ByRunnerDeck)
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"runner-deck {deck.RunnerDeck} opportunities={deck.Opportunities} checked={deck.Checked} check-rate={deck.CheckRate:0.###} "
                + $"affordable={deck.Affordable} affordable-checked={deck.AffordableChecked}"));
        foreach (FreshRemoteOpportunity opportunity in report.MissedAffordable.Take(examples))
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"missed game={opportunity.GameId} sequence={opportunity.Sequence} runner-deck={opportunity.RunnerDeck} "
                + $"corp-deck={opportunity.CorpDeck} server={opportunity.Server} ice={opportunity.IceCount} "
                + $"credits={opportunity.RunnerCredits} grip={opportunity.Grip} agenda={(opportunity.IsAgenda ? "yes" : "no")}"));
        return 0;

        static int ReadInt(string text, string name, int minimum, int maximum) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value >= minimum && value <= maximum
                ? value
                : throw new ArgumentException($"{name} requires an integer from {minimum} to {maximum}.");
        static double Rate(int checkedCount, int opportunities) => opportunities == 0 ? 0 : (double)checkedCount / opportunities;
        static object JsonBucket(FreshRemoteSplit split) => new
        {
            opportunities = split.Opportunities,
            @checked = split.Checked,
            checkRate = Math.Round(Rate(split.Checked, split.Opportunities), 4),
        };
        static string Split(FreshRemoteSplit split) =>
            string.Create(CultureInfo.InvariantCulture, $"{split.Opportunities} checked={split.Checked} rate={split.CheckRate:0.###}");
    }

    /// <summary>The failures that mean a saved game can't be replayed with this build, rather than a defect in the audit.</summary>
    private static bool IsReplayFailure(Exception exception) =>
        exception is System.Text.Json.JsonException or InvalidDataException or InvalidOperationException or ArgumentException
        or AggregateException { InnerException: System.Text.Json.JsonException or InvalidDataException or InvalidOperationException or ArgumentException };
}
