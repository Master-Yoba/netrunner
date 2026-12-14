using System.Diagnostics;
using System.Globalization;
using System.Text;
using Netrunner.AI;
using Netrunner.Cards;
using Netrunner.Core;
using Netrunner.LLM;
using Netrunner.Match.Review;

namespace Netrunner.Match.Llm;

/// <summary>One strategic decision the LLM opponent was asked, and what came of it.</summary>
/// <param name="Outcome">"model" (the model's option), "invalid" or "failed" (the heuristic's, after a bad answer or no answer).</param>
public sealed record LlmOpponentDecision(int Turn, string Prompt, int Options, int Advised, int Chosen, string Outcome, string? Reason,
    int ToolCalls, double Seconds);

/// <summary>
/// The LLM opponent (Wave 4.5 P3): a headless agent whose strategic choices, the turn's actions (installs,
/// runs, advances, plays, scoring), come from a model, while the heuristic handles breaking, paying and the
/// priority windows. Its purpose is play the heuristic never shows; its games feed the lints and reviews.
/// </summary>
/// <remarks>
/// It reads only its own observation (through <see cref="ObservationViewMapper"/>), so it passes the same
/// leak boundary as the offline agents, and it returns only an action the engine issued. A model answer
/// that isn't one of the numbered options gets one retry; after that, or when the model doesn't answer, the
/// heuristic's choice stands. The heuristic is asked every decision, so its memory stays in step and its
/// scores reach the model as advice; when the model picks another option, the heuristic's choice is discarded.
/// </remarks>
public sealed class LlmOpponentAgent : IAgentLifecycle
{
    private readonly OfflineAgent _heuristic;
    private readonly IStrategicDecider _decider;
    private readonly ICardMetadataResolver _metadata;
    private readonly IBehaviorCatalog _behavior;
    private readonly List<(int Turn, string Choice, string Reason)> _recent = [];
    private readonly HashSet<string> _seenCards = new(StringComparer.Ordinal);
    private int _seenGeneration;
    private ActionId? _advice;
    private readonly int? _shortlist;

    public LlmOpponentAgent(OfflineAgent heuristic, IStrategicDecider decider, ICardMetadataResolver metadata, IBehaviorCatalog behavior)
    {
        _heuristic = heuristic ?? throw new ArgumentNullException(nameof(heuristic));
        _decider = decider ?? throw new ArgumentNullException(nameof(decider));
        _metadata = metadata ?? throw new ArgumentNullException(nameof(metadata));
        _behavior = behavior ?? throw new ArgumentNullException(nameof(behavior));
    }

    /// <summary>The LLM opponent for one seat, asking a model over an OpenAI-compatible chat.</summary>
    public static LlmOpponentAgent Create(PlayerSide side, FullMatchDefinition definition, ILlmChatClient client, LlmSampling sampling,
        RulesIndex? rules = null, ModelDeciderSettings? settings = null, int? shortlist = null, bool askRunRezzes = false) =>
        Create(side, definition, new ModelDecider(client, sampling, rules, settings), shortlist, askRunRezzes);

    /// <summary>The opponent for one seat around the standard heuristic of that seat (with its scores kept).</summary>
    public static LlmOpponentAgent Create(PlayerSide side, FullMatchDefinition definition, IStrategicDecider decider, int? shortlist = null,
        bool askRunRezzes = false) =>
        Wrap((OfflineAgent)RatingLadder.CreateAgent("standard", side, definition), definition, decider, shortlist, askRunRezzes);

    /// <summary>
    /// The opponent around a given bot, such as a player's opponent or one restored from a save: its configuration and
    /// state carry over to a copy that keeps its scores for the model.
    /// </summary>
    public static LlmOpponentAgent Wrap(OfflineAgent bot, FullMatchDefinition definition, IStrategicDecider decider, int? shortlist = null,
        bool askRunRezzes = false)
    {
        ArgumentNullException.ThrowIfNull(bot);
        ArgumentNullException.ThrowIfNull(definition);
        var heuristic = new OfflineAgent(bot.Configuration, OfflinePolicies.Create(bot.Configuration),
            new GatewayEvaluationCatalog(definition.Runtime, definition.Behavior), bot.Checkpoint, captureDiagnostics: true);
        // The match's own metadata: on an Elevation pool the Gateway data alone left Elevation cards untitled in the
        // LLM's views (bot loop 1: Sonnet named them by code).
        return new LlmOpponentAgent(heuristic, decider, definition.Metadata, definition.Behavior)
        {
            Shortlist = shortlist,
            AskRunRezzes = askRunRezzes,
        };
    }

    public PlayerSide ControlledSide => _heuristic.ControlledSide;

    /// <summary>The bot it wraps, in step with the game: what a save or a session trace keeps of this opponent.</summary>
    public OfflineAgent Heuristic => _heuristic;

    /// <summary>
    /// When set, the model chooses among only the heuristic's best options, this many (ranked by its priority, then
    /// score), and isn't asked when one remains; the heuristic's own choice is always among them.
    /// </summary>
    public int? Shortlist
    {
        get => _shortlist;
        init => _shortlist = value is null or >= 2 ? value : throw new ArgumentOutOfRangeException(nameof(value), "A shortlist needs at least 2 options.");
    }

    /// <summary>When true, also asks the model on Corp run-timing windows where at least one rez action is legal.</summary>
    public bool AskRunRezzes { get; init; }

    public List<LlmOpponentDecision> Decisions { get; } = [];

    /// <summary>Called with each decision as it is made (progress for a long run).</summary>
    public Action<LlmOpponentDecision>? Decided { get; set; }

    public async ValueTask<ActionId> ChooseActionAsync(Observation observation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(observation);
        ActionId advice = await _heuristic.ChooseActionAsync(observation, cancellationToken).ConfigureAwait(false);
        _advice = advice;
        bool isTurnAction = observation.Decision is { Kind: DecisionKind.TurnAction };
        bool isRunRezCandidate = AskRunRezzes
            && ControlledSide == PlayerSide.Corp
            && observation.Decision is { Kind: DecisionKind.RunTiming }
            && HasRezAction(observation.LegalActions);
        if ((!isTurnAction && !isRunRezCandidate) || observation.LegalActions.Count < 2) return advice;
        ObservationDecision decision = observation.Decision!;

        MatchViewModel view = ObservationViewMapper.Build(observation, _metadata, _behavior);
        bool isRunRez = isRunRezCandidate && ShouldAskRunRez(view, observation.LegalActions, advice);
        if (!isTurnAction && !isRunRez) return advice;
        Func<LegalAction?, string?> describe = HumanGameReview.Describer(view);
        IReadOnlyList<LegalAction> legal = observation.LegalActions;
        Dictionary<ActionId, AgentUtility> scores = _heuristic.LastEvaluation?.Candidates.ToDictionary(candidate => candidate.ActionId, candidate => candidate.Utility)
            ?? [];
        IReadOnlyList<LegalAction> options = Shortlist is { } size && scores.Count == legal.Count ? Shortlisted(legal, scores, advice, size, keepPass: isRunRez) : legal;
        if (options.Count < 2) return advice;
        int advised = options.ToList().FindIndex(action => action.Id == advice) + 1;
        ModelDecider? statefulDecider = _decider is ModelDecider { StatefulSession: true } modelDecider ? modelDecider : null;
        bool stateful = statefulDecider is not null;
        if (statefulDecider is not null && _seenGeneration != statefulDecider.HistoryGeneration)
        {
            _seenCards.Clear();
            _seenGeneration = statefulDecider.HistoryGeneration;
        }
        HashSet<string>? turnSeen = stateful ? new HashSet<string>(_seenCards, StringComparer.Ordinal) : null;
        string request = Request(view, options, describe, scores, advised, stateful, turnSeen, isRunRez);

        var watch = Stopwatch.StartNew();
        StrategicVerdict verdict = statefulDecider is not null
            ? await statefulDecider.DecideAsync(ControlledSide, request, options.Count, () =>
            {
                // Overflow compaction dropped older turns: rebuild this turn's prompt with the full visible glossary
                // before retrying so cards introduced in trimmed turns keep their rules text.
                turnSeen = new HashSet<string>(StringComparer.Ordinal);
                _seenCards.Clear();
                _seenGeneration = statefulDecider.HistoryGeneration;
                return Request(view, options, describe, scores, advised, stateful: true, turnSeen, isRunRez);
            }, cancellationToken).ConfigureAwait(false)
            : await _decider.DecideAsync(ControlledSide, request, options.Count, cancellationToken).ConfigureAwait(false);
        watch.Stop();
        (int? choice, string? reason, string? failure, int toolCalls) = (verdict.Option is >= 1 && verdict.Option <= options.Count ? verdict.Option : null,
            verdict.Reason, verdict.Failure, verdict.ToolCalls);

        string outcome = choice is not null ? "model" : failure is not null ? "failed" : "invalid";
        int chosen = choice ?? advised;
        var made = new LlmOpponentDecision(view.Turn.TurnNumber ?? 0, decision.Prompt, legal.Count, Position(legal, options[advised - 1]),
            Position(legal, options[chosen - 1]), outcome, reason ?? failure, toolCalls, watch.Elapsed.TotalSeconds);
        Decisions.Add(made);
        Decided?.Invoke(made);
        if (choice is not null)
        {
            if (turnSeen is not null) _seenCards.UnionWith(turnSeen);
            _recent.Add((view.Turn.TurnNumber ?? 0, describe(options[chosen - 1]) ?? options[chosen - 1].Description, reason ?? ""));
            if (_recent.Count > 6) _recent.RemoveAt(0);
        }
        return options[chosen - 1].Id;
    }

    public void Observe(Observation observation, long actionSequence) => _heuristic.Observe(observation, actionSequence);

    public void CommitDecision(DecisionId decisionId, long revision, ActionId actionId, long actionSequence)
    {
        // The heuristic commits only its own choice; another one is the model's, and the heuristic's is dropped.
        if (_advice == actionId) _heuristic.CommitDecision(decisionId, revision, actionId, actionSequence);
        else _heuristic.DiscardDecision();
        _advice = null;
    }

    public void DiscardDecision()
    {
        _heuristic.DiscardDecision();
        _advice = null;
    }

    /// <summary>The heuristic's best <paramref name="size"/> options, its own choice, and (for run-rez windows) PassPriority, in the engine's order.</summary>
    private static List<LegalAction> Shortlisted(IReadOnlyList<LegalAction> legal, Dictionary<ActionId, AgentUtility> scores, ActionId advice, int size, bool keepPass)
    {
        HashSet<ActionId> best = [.. legal.OrderByDescending(action => scores[action.Id].Priority).ThenByDescending(action => scores[action.Id].Score)
            .Take(size).Select(action => action.Id), advice];
        if (keepPass && legal.FirstOrDefault(action => action.Kind == ActionKind.PassPriority) is { } pass) best.Add(pass.Id);
        return [.. legal.Where(action => best.Contains(action.Id))];
    }

    private static bool HasRezAction(IReadOnlyList<LegalAction> legal) =>
        legal.Any(action => action.Parameters is RezCardParameters or RunIceParameters);

    /// <summary>
    /// 3-part format-agnostic gate for Corp run-timing rez windows:
    /// (1) the heuristic recommends a non-Pass action (so the model can veto bad rezzes/abilities),
    /// (2) a legal rez targets the attacked server (approached ICE or attacked server root), or
    /// (3) the run is in its single pre-breach window (covering cross-server reactive cards like Magistrate or Spin Doctor).
    /// </summary>
    private static bool ShouldAskRunRez(MatchViewModel view, IReadOnlyList<LegalAction> legal, ActionId advice)
    {
        if (legal.FirstOrDefault(action => action.Id == advice) is { Kind: not ActionKind.PassPriority }) return true;
        if (view.Run is not { } run) return false;
        ServerViewModel? attacked = view.Servers.FirstOrDefault(server => server.Id == run.AttackedServerId);
        if (attacked is not null)
        {
            var attackedCards = new HashSet<string>(
                attacked.Ice.Concat(attacked.Root).OfType<CardViewModel>().Select(card => card.Id),
                StringComparer.Ordinal);
            foreach (LegalAction action in legal)
            {
                if (action.Parameters is RunIceParameters) return true;
                if (action.Parameters is RezCardParameters rez && attackedCards.Contains(rez.CardId.Value)) return true;
            }
            bool preBreach = attacked.Ice.Count == 0
                ? run.Step == RunTimingStep.InitiationPaidWindow
                : run.Step == RunTimingStep.AfterMovePaidWindow && run.CurrentIce is null;
            if (preBreach) return true;
        }
        return false;
    }

    private static int Position(IReadOnlyList<LegalAction> legal, LegalAction action) => legal.ToList().IndexOf(action) + 1;

    private string Request(MatchViewModel view, IReadOnlyList<LegalAction> options, Func<LegalAction?, string?> describe,
        Dictionary<ActionId, AgentUtility> scores, int advised, bool stateful, HashSet<string>? turnSeen, bool isRunRez)
    {
        var text = new StringBuilder();
        text.Append(LlmBoardText.Board(view, _behavior));
        string glossary = LlmBoardText.Glossary(view, turnSeen);
        if (glossary.Length > 0)
        {
            text.AppendLine();
            text.AppendLine(stateful && _seenCards.Count > 0 ? "New cards in view:" : "Cards in view:");
            text.Append(glossary);
        }
        if (!stateful && _recent.Count > 0)
        {
            text.AppendLine();
            text.AppendLine("Your recent choices:");
            foreach ((int turn, string choice, string reason) in _recent)
                text.AppendLine(CultureInfo.InvariantCulture, $"- turn {turn}: {choice}{(reason.Length > 0 ? $" ({reason})" : "")}");
        }
        text.AppendLine();
        text.AppendLine(isRunRez
            ? "Corp rez window during a run (you may rez to defend/tax, or pass to save credits and bluff; heuristic score and reason in brackets):"
            : "Your options now (the heuristic's score and reason in brackets):");
        for (int index = 0; index < options.Count; index++)
        {
            string score = scores.TryGetValue(options[index].Id, out AgentUtility? utility) ? $" [{utility.Score}: {utility.Reason}]" : "";
            text.AppendLine(CultureInfo.InvariantCulture, $"{index + 1}. {describe(options[index]) ?? options[index].Description}{score}");
        }
        text.AppendLine();
        text.AppendLine(CultureInfo.InvariantCulture, $"The heuristic would choose option {advised}.");
        return text.ToString();
    }

    /// <summary>Reads {"option": n, "reason": "..."} from an answer; null unless n is one of the options.</summary>
    public static (int? Option, string? Reason) Parse(string? content, int options) => ModelDecider.Parse(content, options);
}
