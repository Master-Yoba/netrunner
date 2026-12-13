using Netrunner.AI;
using Netrunner.Cards;
using Netrunner.Core;

namespace Netrunner.Match;

/// <summary>
/// One fresh unadvanced remote opportunity: a Corp root card it installed in a remote during a Corp turn, still in that
/// remote's root, face-down (unrezzed) and with no advancement counters at the first Runner action decision of the
/// immediately following Runner turn. <see cref="Checked"/> says whether the Runner ran that server during that turn and
/// <see cref="Stolen"/> is the ground-truth post-hoc whether an agenda there was stolen that turn; neither is ever fed to
/// the Runner.
/// </summary>
public sealed record FreshRemoteOpportunity(
    string GameId,
    long Sequence,
    int Turn,
    string RunnerDeck,
    string CorpDeck,
    string Server,
    int IceCount,
    int RunnerCredits,
    int Grip,
    bool Bare,
    bool Affordable,
    bool IsAgenda,
    bool Checked,
    bool Stolen);

/// <summary>A bucket of opportunities with the share the Runner checked (ran) them.</summary>
public sealed record FreshRemoteSplit(int Opportunities, int Checked)
{
    public double CheckRate => Opportunities == 0 ? 0 : (double)Checked / Opportunities;
}

/// <summary>One Runner deck's row of the breakdown.</summary>
public sealed record FreshRemoteDeckRow(string RunnerDeck, int Opportunities, int Checked, int Affordable, int AffordableChecked)
{
    public double CheckRate => Opportunities == 0 ? 0 : (double)Checked / Opportunities;
}

/// <summary>
/// The whole audit: the totals, the bare (0 ICE) versus iced (1+ ICE) split each over all opportunities and the affordable
/// ones, the per-Runner-deck breakdown, and every missed affordable check (affordable but never run) in game order.
/// </summary>
public sealed record FreshRemoteReport(
    int Games,
    int Opportunities,
    int Checked,
    int Agendas,
    int AgendasChecked,
    int AgendasStolen,
    FreshRemoteSplit BareAll,
    FreshRemoteSplit BareAffordable,
    FreshRemoteSplit IcedAll,
    FreshRemoteSplit IcedAffordable,
    IReadOnlyList<FreshRemoteDeckRow> ByRunnerDeck,
    IReadOnlyList<FreshRemoteOpportunity> MissedAffordable);

/// <summary>
/// The read-only fresh-remote audit: replays saved ladder games and, at the first Runner action decision of the turn after
/// the Corp rooted a card in a remote, measures whether that card was still face-down and unadvanced, whether the Runner
/// could have checked it (the run model says it can get in for at most half its credits, not lethally, with a grip of 3 or
/// more), and whether the Runner ran that server during the turn. Ground truth (agenda, stolen) is recorded for the table
/// only and never used by the Runner.
/// </summary>
public static class RunnerFreshRemoteAudit
{
    /// <summary>Audits one saved game, in replay order.</summary>
    public static IReadOnlyList<FreshRemoteOpportunity> AuditGame(LadderSavedGame saved, FullMatchDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(definition);
        var walk = new Walk(saved, definition);
        GameState state = saved.Replay.InitialSnapshot.ToState();
        foreach (ReplayAction recorded in saved.Replay.Actions)
        {
            LegalAction? chosen = state.PendingDecision?.LegalActions.FirstOrDefault(action => action.Id == recorded.Submission.ActionId);
            ApplyResult applied = GameEngine.Apply(state, recorded.Submission, definition.Behavior, definition.Runtime);
            if (!applied.Accepted) break;
            if (chosen is not null) walk.Step(state, chosen, recorded, applied.State);
            state = applied.State;
        }

        walk.End(state);
        return walk.Found;
    }

    /// <summary>
    /// Audits every game, replaying on up to <paramref name="workers"/> threads; the opportunities merge in game order, so
    /// the report doesn't depend on the worker count.
    /// </summary>
    public static FreshRemoteReport Audit(IEnumerable<(LadderSavedGame Game, FullMatchDefinition Definition)> games, int workers = 1)
    {
        ArgumentNullException.ThrowIfNull(games);
        (LadderSavedGame Game, FullMatchDefinition Definition)[] list = [.. games];
        var perGame = new IReadOnlyList<FreshRemoteOpportunity>[list.Length];
        Parallel.For(0, list.Length, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, workers) },
            index => perGame[index] = AuditGame(list[index].Game, list[index].Definition));
        var all = new List<FreshRemoteOpportunity>();
        foreach (IReadOnlyList<FreshRemoteOpportunity> game in perGame) all.AddRange(game);
        return Report(list.Length, all);
    }

    private static FreshRemoteReport Report(int games, List<FreshRemoteOpportunity> all)
    {
        static FreshRemoteSplit Bucket(IEnumerable<FreshRemoteOpportunity> bucket) => new(bucket.Count(), bucket.Count(opportunity => opportunity.Checked));
        IEnumerable<FreshRemoteOpportunity> Bare(Func<FreshRemoteOpportunity, bool> filter) => all.Where(filter);
        FreshRemoteSplit bareAll = Bucket(Bare(opportunity => opportunity.Bare));
        FreshRemoteSplit bareAffordable = Bucket(Bare(opportunity => opportunity.Bare && opportunity.Affordable));
        FreshRemoteSplit icedAll = Bucket(Bare(opportunity => !opportunity.Bare));
        FreshRemoteSplit icedAffordable = Bucket(Bare(opportunity => !opportunity.Bare && opportunity.Affordable));
        IReadOnlyList<FreshRemoteDeckRow> byDeck =
        [
            .. all.GroupBy(opportunity => opportunity.RunnerDeck, StringComparer.Ordinal)
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => new FreshRemoteDeckRow(group.Key, group.Count(),
                    group.Count(opportunity => opportunity.Checked),
                    group.Count(opportunity => opportunity.Affordable),
                    group.Count(opportunity => opportunity.Affordable && opportunity.Checked))),
        ];
        return new FreshRemoteReport(
            games,
            all.Count,
            all.Count(opportunity => opportunity.Checked),
            all.Count(opportunity => opportunity.IsAgenda),
            all.Count(opportunity => opportunity.IsAgenda && opportunity.Checked),
            all.Count(opportunity => opportunity.IsAgenda && opportunity.Stolen),
            bareAll,
            bareAffordable,
            icedAll,
            icedAffordable,
            byDeck,
            [.. all.Where(opportunity => opportunity.Affordable && !opportunity.Checked)]);
    }

    /// <summary>One install waiting for the next Runner turn's check.</summary>
    private sealed record Pending(CardInstanceId Card, long InstallSequence, int Turn);

    /// <summary>A checked opportunity carried through its Runner turn until it is flushed with its run and steal facts.</summary>
    private sealed class Active
    {
        public required CardInstanceId Card { get; init; }
        public required ServerId Server { get; init; }
        public required long InstallSequence { get; init; }
        public required int Turn { get; init; }
        public required int IceCount { get; init; }
        public required int RunnerCredits { get; init; }
        public required int Grip { get; init; }
        public required bool Affordable { get; init; }
        public required bool IsAgenda { get; init; }
        public bool Stolen;
    }

    private sealed class Walk(LadderSavedGame saved, FullMatchDefinition definition)
    {
        private readonly GatewayEvaluationCatalog _catalog = new(definition.Runtime, definition.Behavior);
        private readonly string _runnerDeck = Deck(definition.Request.RunnerDeck);
        private readonly string _corpDeck = Deck(definition.Request.CorpDeck);
        private readonly List<Pending> _pending = [];
        private readonly List<Active> _active = [];
        private readonly HashSet<ServerId> _ranServers = [];
        private bool _checkPending;
        private bool _checkedTurn;

        public List<FreshRemoteOpportunity> Found { get; } = [];

        public void Step(GameState before, LegalAction chosen, ReplayAction recorded, GameState after)
        {
            PlayerSide actor = before.GetPlayer(recorded.Submission.Actor).Side;

            // Any card newly entering a remote's root during the Corp's turn (basic install, behavior-choice install
            // such as Off the Books, or card-effect install) is remembered for the next Runner turn's check.
            if (before.Turn.ActiveSide == PlayerSide.Corp)
            {
                foreach (ZoneState afterZone in after.Zones)
                {
                    if (afterZone.Kind != ZoneKind.ServerRoot || afterZone.ServerId is not { } serverId) continue;
                    if (after.Servers.FirstOrDefault(entry => entry.Id == serverId) is not { Kind: ServerKind.Remote }) continue;
                    foreach (CardInstanceId cardId in afterZone.CardIds)
                    {
                        if (_pending.Any(entry => entry.Card == cardId)) continue;
                        CardInstanceState? beforeCard = before.Cards.FirstOrDefault(entry => entry.Id == cardId);
                        if (beforeCard is not null && before.GetZone(beforeCard.ZoneId).Kind == ZoneKind.ServerRoot) continue;
                        _pending.Add(new(cardId, recorded.Sequence, before.Turn.TurnNumber));
                    }
                }
            }

            // A Runner turn just began; its first turn action is where the pending installs are checked.
            if (before.Turn.ActiveSide != PlayerSide.Runner && after.Turn.ActiveSide == PlayerSide.Runner)
            {
                _checkPending = true;
                _checkedTurn = false;
                _ranServers.Clear();
            }

            if (_checkPending && actor == PlayerSide.Runner && before.Turn.ActiveSide == PlayerSide.Runner
                && before.RunState is null && before.PendingDecision?.Kind == DecisionKind.TurnAction)
            {
                _checkPending = false;
                _checkedTurn = true;
                Check(before);
            }

            // The Runner's turn just ended: close out its checked opportunities with the runs and steals it made.
            if (before.Turn.ActiveSide == PlayerSide.Runner && after.Turn.ActiveSide != PlayerSide.Runner)
            {
                FlushActive();
                _checkedTurn = false;
            }

            // During the checked Runner turn: which servers it ran (basic runs, run events, and abilities), and
            // whether a watched agenda reached the score zone.
            if (_checkedTurn)
            {
                if (actor == PlayerSide.Runner && chosen.Parameters is RunServerParameters run)
                    _ranServers.Add(run.ServerId);
                if (after.RunState is { } liveRun
                    && (before.RunState is null || before.RunState.Id != liveRun.Id
                        || before.RunState.AttackedServer != liveRun.AttackedServer))
                    _ranServers.Add(liveRun.AttackedServer);
                if (_active.Count > 0)
                {
                    IReadOnlyList<CardInstanceId> scored = after.GetZone(ZoneKind.RunnerScore).CardIds;
                    foreach (Active active in _active)
                        if (!active.Stolen && scored.Contains(active.Card)) active.Stolen = true;
                }
            }
        }

        public void End(GameState state) => FlushActive();

        /// <summary>Checks the installs the Corp made last turn against the Runner's public view at its first turn action.</summary>
        private void Check(GameState before)
        {
            if (_pending.Count == 0)
            {
                _pending.Clear();
                return;
            }

            Observation observation = ObservationBuilder.Build(before, PlayerSide.Runner, definition.Behavior, definition.Runtime);
            AgentFeatures features = ObservationReader.Read(observation, AgentFeatures.VersionWithHiddenAdvancements);
            int grip = features.Board.HiddenZoneCounts.RunnerGrip;
            int credits = features.Board.Players.Runner.Credits;
            int clicks = Math.Max(0, features.Board.Players.Runner.Clicks - 1);
            foreach (Pending pending in _pending)
            {
                CardInstanceState? card = before.Cards.FirstOrDefault(entry => entry.Id == pending.Card);
                if (card is null) continue;
                ZoneState zone = before.GetZone(card.ZoneId);
                if (zone.Kind != ZoneKind.ServerRoot || zone.ServerId is not { } placed) continue;
                ServerState? server = before.Servers.FirstOrDefault(entry => entry.Id == placed);
                if (server is not { Kind: ServerKind.Remote }) continue;
                // Fresh and unadvanced: still there, face-down (unrezzed and not installed face-up, e.g. Sacrifice Zone
                // Expansion), and with no counters.
                if (card.Rezzed || card.FaceUp || card.AdvancementCounters != 0) continue;

                int iceCount = features.Board.Servers.FirstOrDefault(entry => entry.Id == server.Id.Value)?.Ice.Length ?? 0;
                RunForecast forecast = RunModel.Forecast(observation, _catalog, server.Id.Value, clicks);
                // Affordable: the Runner can get in, spends at most half its credits (breaking plus tolls plus what a
                // fired subroutine could drain), takes no lethal damage, and holds a grip of 3 or more.
                bool affordable = forecast.CanGetIn && forecast.Credits + forecast.CreditsLost <= credits / 2
                    && forecast.Damage < grip && grip >= 3;
                bool isAgenda = _catalog.TryGet(card.DefinitionId, out CardEvaluationDescriptor descriptor) && descriptor.Agenda is not null;
                _active.Add(new Active
                {
                    Card = pending.Card,
                    Server = server.Id,
                    InstallSequence = pending.InstallSequence,
                    Turn = pending.Turn,
                    IceCount = iceCount,
                    RunnerCredits = credits,
                    Grip = grip,
                    Affordable = affordable,
                    IsAgenda = isAgenda,
                });
            }

            _pending.Clear();
        }

        private void FlushActive()
        {
            foreach (Active active in _active)
                Found.Add(new FreshRemoteOpportunity(saved.Game.Id, active.InstallSequence, active.Turn,
                    _runnerDeck, _corpDeck, active.Server.Value, active.IceCount, active.RunnerCredits, active.Grip,
                    active.IceCount == 0, active.Affordable, active.IsAgenda,
                    _ranServers.Contains(active.Server), active.Stolen));
            _active.Clear();
            _ranServers.Clear();
        }

        private static string Deck(DeckRequest deck) => deck.PresetId ?? "custom";
    }
}
