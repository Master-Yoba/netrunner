using Netrunner.Core;

namespace Netrunner.Match;

/// <summary>Which way a ladder metric's paired difference counts as an improvement for the evaluated side.</summary>
public enum LadderMetricDirection
{
    Higher,
    Lower,
}

/// <summary>
/// Per-game scalar metrics for the ladder's paired target/guard gate (bot plan N2): one replay of a
/// saved game computes, for one evaluated side, its score, the agenda points stolen from each server,
/// the Corp's scored agendas, the final turn, the oddity lints' findings for that side, and how often
/// each requested card was meaningfully used. <c>ai-ladder</c> only collects metrics when a
/// <c>--target</c> or <c>--guard</c> asks for them, so a plain ladder pays nothing for them.
/// </summary>
public static class LadderMetrics
{
    /// <summary>The metrics computed from the game itself, beside the <c>lint:</c> and <c>use:</c> families.</summary>
    public static IReadOnlyList<string> Fixed { get; } =
        ["score", "hq-steals", "rd-steals", "remote-steals", "archives-steals", "central-steals", "agendas-scored", "turns"];

    /// <summary>Whether a metric name is one of the fixed metrics, a known <c>lint:&lt;id&gt;</c>, or a <c>use:&lt;title&gt;</c>.</summary>
    public static bool IsKnownMetric(string metric)
    {
        ArgumentNullException.ThrowIfNull(metric);
        return Fixed.Contains(metric, StringComparer.Ordinal)
            || metric.StartsWith("lint:", StringComparison.Ordinal) && OddityLints.All.Any(lint => lint.Id == metric[5..])
            || metric.StartsWith("use:", StringComparison.Ordinal) && metric.Length > "use:".Length;
    }

    /// <summary>
    /// The direction a metric's difference counts as an improvement for the evaluated side when the
    /// request does not name one: the side's own score and its own card uses are higher-is-better;
    /// steals are the Corp's leak and the Runner's gain; the Corp's scored agendas and the turn count
    /// are the Corp's tempo. Null for an unknown metric.
    /// </summary>
    public static LadderMetricDirection? DefaultDirection(string metric, PlayerSide side)
    {
        ArgumentNullException.ThrowIfNull(metric);
        return metric switch
        {
            "score" => LadderMetricDirection.Higher,
            "hq-steals" or "rd-steals" or "remote-steals" or "archives-steals" or "central-steals" =>
                side == PlayerSide.Corp ? LadderMetricDirection.Lower : LadderMetricDirection.Higher,
            "agendas-scored" => side == PlayerSide.Corp ? LadderMetricDirection.Higher : LadderMetricDirection.Lower,
            "turns" => side == PlayerSide.Corp ? LadderMetricDirection.Lower : LadderMetricDirection.Higher,
            _ when metric.StartsWith("lint:", StringComparison.Ordinal) => LadderMetricDirection.Lower,
            _ when metric.StartsWith("use:", StringComparison.Ordinal) => LadderMetricDirection.Higher,
            _ => null,
        };
    }

    /// <summary>
    /// The requested metrics' values for one finished game and one evaluated side. Every requested name
    /// comes back, zero where the game holds none; an unknown name is rejected. Steal points are the
    /// agendas' own value in the Runner's score area (<see cref="AgendaBehaviorSpec.PointsIn"/>), the
    /// value the engine adds when the agenda is stolen, attributed to the server the run attacked.
    /// </summary>
    public static IReadOnlyDictionary<string, double> Collect(LadderSavedGame saved, FullMatchDefinition definition, PlayerSide side,
        IReadOnlyCollection<string> metrics)
    {
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(metrics);
        string[] requested = metrics.ToArray();
        foreach (string metric in requested)
            if (!IsKnownMetric(metric))
                throw new ArgumentException($"Unknown ladder metric '{metric}'.", nameof(metrics));

        string[] lintIds = [.. requested.Where(metric => metric.StartsWith("lint:", StringComparison.Ordinal))
            .Select(metric => metric[5..]).Distinct(StringComparer.Ordinal)];
        string[] useTitles = [.. requested.Where(metric => metric.StartsWith("use:", StringComparison.Ordinal))
            .Select(metric => metric["use:".Length..]).Distinct(StringComparer.OrdinalIgnoreCase)];
        var walk = new Walk(useTitles);

        GameState state = saved.Replay.InitialSnapshot.ToState();
        foreach (ReplayAction recorded in saved.Replay.Actions)
        {
            LegalAction? chosen = state.PendingDecision?.LegalActions.FirstOrDefault(action => action.Id == recorded.Submission.ActionId);
            ApplyResult applied = GameEngine.Apply(state, recorded.Submission, definition.Behavior, definition.Runtime);
            if (!applied.Accepted) break;
            if (chosen is not null) walk.Step(state, chosen, recorded, applied.State, side, definition);
            state = applied.State;
        }
        walk.End(state);

        // The lint counts come from the oddity lints themselves, over the same saved game, when asked.
        Dictionary<string, int>? lintCounts = null;
        if (lintIds.Length > 0)
        {
            lintCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (OddityFinding finding in OddityLints.Run(saved, definition))
                if (finding.Side == side && lintIds.Contains(finding.LintId, StringComparer.Ordinal))
                    lintCounts[finding.LintId] = lintCounts.GetValueOrDefault(finding.LintId) + 1;
        }

        var values = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (string metric in requested)
            values[metric] = metric switch
            {
                "score" => side == PlayerSide.Corp ? saved.CorpScore : 1 - saved.CorpScore,
                "hq-steals" => walk.HqSteals,
                "rd-steals" => walk.RdSteals,
                "remote-steals" => walk.RemoteSteals,
                "archives-steals" => walk.ArchivesSteals,
                "central-steals" => walk.HqSteals + walk.RdSteals + walk.ArchivesSteals,
                "agendas-scored" => walk.CorpAgendasScored,
                "turns" => walk.Turns,
                _ when metric.StartsWith("lint:", StringComparison.Ordinal) => lintCounts?.GetValueOrDefault(metric[5..]) ?? 0,
                _ => walk.Uses.GetValueOrDefault(metric["use:".Length..]),
            };
        return values;
    }

    /// <summary>One game's replay walk: the stolen agenda points per server, the Corp's scores, and the requested card uses.</summary>
    private sealed class Walk(string[] useTitles)
    {
        private readonly HashSet<string> _useTitles = new(useTitles, StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _uses = new(StringComparer.OrdinalIgnoreCase);

        public double HqSteals { get; private set; }
        public double RdSteals { get; private set; }
        public double RemoteSteals { get; private set; }
        public double ArchivesSteals { get; private set; }
        public int CorpAgendasScored { get; private set; }
        public int Turns { get; private set; }
        public IReadOnlyDictionary<string, int> Uses => _uses;

        public void Step(GameState before, LegalAction chosen, ReplayAction recorded, GameState after, PlayerSide side,
            FullMatchDefinition definition)
        {
            PlayerSide actor = before.GetPlayer(recorded.Submission.Actor).Side;

            // An agenda newly entering the Runner's score area during a run is stolen from the server the run attacked;
            // a steal outside a run (Detente's access) has no attacked server and is left unattributed.
            foreach (CardInstanceId stolen in after.GetZone(ZoneKind.RunnerScore).CardIds.Except(before.GetZone(ZoneKind.RunnerScore).CardIds))
            {
                RunState? run = before.RunState ?? after.RunState;
                if (run is null || !definition.Behavior.TryGetAgenda(before.GetCard(stolen).DefinitionId, out AgendaBehaviorSpec agenda))
                    continue;
                double points = agenda.PointsIn(PlayerSide.Runner);
                switch (before.Servers.FirstOrDefault(server => server.Id == run.AttackedServer)?.Kind)
                {
                    case ServerKind.Headquarters: HqSteals += points; break;
                    case ServerKind.RAndD: RdSteals += points; break;
                    case ServerKind.Archives: ArchivesSteals += points; break;
                    case ServerKind.Remote: RemoteSteals += points; break;
                }
            }

            CorpAgendasScored += after.GetZone(ZoneKind.CorpScore).CardIds.Except(before.GetZone(ZoneKind.CorpScore).CardIds).Count();
            if (_useTitles.Count > 0 && actor == side) CountUse(before, chosen, side, definition);
        }

        public void End(GameState state) => Turns = state.Turn.TurnNumber;

        /// <summary>
        /// A meaningful use by the evaluated side: a play (event or operation), a rez, an advance, an
        /// ability activation or trigger use, or — for the Runner — an install. A Corp install is not a
        /// use on its own: cards go in face-down, and rezzing or advancing them is what counts.
        /// </summary>
        private void CountUse(GameState before, LegalAction chosen, PlayerSide side, FullMatchDefinition definition)
        {
            CardDefinitionId? source = chosen.Kind switch
            {
                ActionKind.PlayCard when chosen.Parameters is PlayCardParameters play => Definition(before, play.CardId),
                ActionKind.InstallCard when side == PlayerSide.Runner && chosen.Parameters is InstallCardParameters { FinalizeSelection: true } install =>
                    Definition(before, install.CardId),
                ActionKind.RezCard when chosen.Parameters is RezCardParameters rez => Definition(before, rez.CardId),
                ActionKind.RezIce when chosen.Parameters is RunIceParameters ice => Definition(before, ice.IceId),
                ActionKind.AdvanceCard when chosen.Parameters is AdvanceCardParameters advance => Definition(before, advance.CardId),
                ActionKind.UseAbility when chosen.Parameters is AbilityActionParameters ability => Definition(before, ability.SourceCardId),
                ActionKind.UseTrigger when chosen.Parameters is TriggerChoiceParameters trigger => TriggerSource(before, trigger.TriggerId),
                _ => null,
            };
            if (source is not { } definitionId) return;
            if (!definition.Metadata.TryResolve(definitionId.Value, out CardPresentationMetadata metadata)) return;
            if (_useTitles.Contains(metadata.Title)) _uses[metadata.Title] = _uses.GetValueOrDefault(metadata.Title) + 1;
        }

        /// <summary>The definition a trigger was invoked for, from the resolution stack its choice was issued on.</summary>
        private static CardDefinitionId? TriggerSource(GameState before, TriggerId triggerId)
        {
            foreach (ResolutionFrame frame in before.ResolutionStack)
                if (frame is EffectCheckpointFrame checkpoint)
                    foreach (TriggerInvocation invocation in checkpoint.TriggerQueue)
                        if (invocation.Id == triggerId)
                            return invocation.SourceDefinitionId
                                ?? (invocation.SourceCardId is { } source ? before.GetCard(source).DefinitionId : null);
            return null;
        }

        private static CardDefinitionId Definition(GameState state, CardInstanceId cardId) => state.GetCard(cardId).DefinitionId;
    }
}
