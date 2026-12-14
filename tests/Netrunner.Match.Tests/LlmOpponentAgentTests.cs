using Netrunner.Cards;
using Netrunner.LLM;
using Netrunner.Match.Llm;
using Xunit;

namespace Netrunner.Match.Tests;

public sealed class LlmOpponentAgentTests
{
    [Theory]
    [InlineData("{\"option\": 2, \"reason\": \"why\"}", 2)]
    [InlineData("```json\n{\"option\": \"3\"}\n```", 3)]
    [InlineData("{\"option\": 9}", null)]
    [InlineData("{\"option\": 0}", null)]
    [InlineData("I pick two", null)]
    [InlineData("", null)]
    public void AnAnswerMustNameOneOfTheOptions(string answer, int? option) =>
        Assert.Equal(option, LlmOpponentAgent.Parse(answer, 4).Option);

    [Fact]
    public async Task AGameWithBadAnswersFinishesOnTheEngineSActionsOnly()
    {
        if (CardDataResource.EmbeddedMode != CardDataResource.OfficialMode) return;
        var model = new ScriptedModel();
        LlmOpponentAgent? corp = null;
        var game = new LadderGame("llm-vs-standard-test", "gateway-quick-and-dirty~gateway-party-hard", 7UL, "llm", "standard");
        LadderSavedGame? saved = null;
        LadderGameResult result = await RatingLadder.PlayAsync(game, RatingLadder.DefaultActionCap, value => saved = value,
            (entrant, side, definition) => entrant == "llm"
                ? corp = LlmOpponentAgent.Create(side, definition, model, new LlmSampling(0.6))
                : RatingLadder.CreateAgent(entrant, side, definition));

        Assert.Null(result.Error);
        Assert.False(result.Capped);
        Assert.NotNull(saved);
        Assert.NotNull(corp);
        // Every outcome came up: the model's option, a bad answer twice, and a server failure.
        Assert.Contains(corp.Decisions, decision => decision.Outcome == "model");
        Assert.Contains(corp.Decisions, decision => decision.Outcome == "invalid");
        Assert.Contains(corp.Decisions, decision => decision.Outcome == "failed");
        Assert.All(corp.Decisions, decision => Assert.InRange(decision.Chosen, 1, decision.Options));
        Assert.Contains(corp.Decisions, decision => decision.Outcome == "model" && decision.Chosen != decision.Advised);
        // The prompt holds the Corp's own view: its hand by name, the Runner's grip only counted.
        Assert.All(model.Requests, request => Assert.Matches(@"grip \d+ cards", request));
        Assert.Contains(model.Requests, request => request.Contains("HQ [", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AShortlistOffersOnlyTheHeuristicsBestOptions()
    {
        if (CardDataResource.EmbeddedMode != CardDataResource.OfficialMode) return;
        var decider = new LastOptionDecider();
        LlmOpponentAgent? runner = null;
        var game = new LadderGame("standard-vs-llm-test", "gateway-quick-and-dirty~gateway-party-hard", 7UL, "standard", "llm");
        LadderGameResult result = await RatingLadder.PlayAsync(game, RatingLadder.DefaultActionCap, _ => { },
            (entrant, side, definition) => entrant == "llm"
                ? runner = LlmOpponentAgent.Create(side, definition, decider, shortlist: 3)
                : RatingLadder.CreateAgent(entrant, side, definition));

        Assert.Null(result.Error);
        Assert.NotNull(runner);
        Assert.NotEmpty(decider.Offered);
        Assert.All(decider.Offered, options => Assert.InRange(options, 2, 4));
        // The decisions record positions among every legal option, as without a shortlist.
        Assert.Contains(runner.Decisions, decision => decision.Options > 4);
        Assert.All(runner.Decisions, decision => Assert.InRange(decision.Chosen, 1, decision.Options));
        Assert.Contains(runner.Decisions, decision => decision.Chosen != decision.Advised);
        Assert.Throws<ArgumentOutOfRangeException>(() => LlmOpponentAgent.Create(Netrunner.Core.PlayerSide.Runner,
            RulesFuzzRunner.CreateDefinition("gateway-quick-and-dirty~gateway-party-hard", 7UL), decider, shortlist: 1));
    }

    [Fact]
    public async Task ToolArgumentsThatArentAnObjectGetAToolErrorAndTheDecisionGoesOn()
    {
        var model = new ToolCallingModel("[]", "\"Hedge Fund\"", "42", "{not json", "null");
        StrategicVerdict verdict = await new ModelDecider(model, new LlmSampling(), settings: new ModelDeciderSettings(MaxToolCalls: 5))
            .DecideAsync(Netrunner.Core.PlayerSide.Corp, "Options:\n1. Click for a credit\n", 1, CancellationToken.None);

        Assert.Equal(1, verdict.Option);
        Assert.Null(verdict.Failure);
        Assert.Equal(5, verdict.ToolCalls);
        Assert.Equal(
            ["The arguments must be a JSON object.", "The arguments must be a JSON object.", "The arguments must be a JSON object.",
                "The arguments weren't valid JSON.", "There is no tool called 'look'."],
            model.ToolReplies);
    }

    [Fact]
    public async Task StatefulSessionKeepsHistoryRollsBackFailuresAndCompacts()
    {
        var model = new StatefulTestModel();
        var decider = new ModelDecider(model, new LlmSampling(),
            settings: new ModelDeciderSettings(MaxToolCalls: 0, CardText: false, StructuredAnswer: true, StatefulSession: true));

        // 1: valid decision -> 2 messages (system + user1).
        model.NextOutcome = "ok";
        StrategicVerdict first = await decider.DecideAsync(Netrunner.Core.PlayerSide.Corp, "Turn 1", 2, CancellationToken.None);
        Assert.Equal(1, first.Option);
        Assert.Equal(2, model.MessageCounts[^1]);

        // 2: transport error -> 4 messages sent, history stays at 3 (system + pair 1).
        model.NextOutcome = "throw";
        StrategicVerdict failed = await decider.DecideAsync(Netrunner.Core.PlayerSide.Corp, "Turn 2 fail", 2, CancellationToken.None);
        Assert.Null(failed.Option);
        Assert.NotNull(failed.Failure);
        Assert.Equal(4, model.MessageCounts[^1]);

        // 3: invalid twice -> history still stays at 3.
        model.NextOutcome = "invalid";
        StrategicVerdict invalid = await decider.DecideAsync(Netrunner.Core.PlayerSide.Corp, "Turn 3 invalid", 2, CancellationToken.None);
        Assert.Null(invalid.Option);
        Assert.Null(invalid.Failure);

        // 4: valid decision -> still sees 4 messages (system + pair 1 + user4), no leaked failures.
        model.NextOutcome = "ok";
        StrategicVerdict recovered = await decider.DecideAsync(Netrunner.Core.PlayerSide.Corp, "Turn 4", 2, CancellationToken.None);
        Assert.Equal(1, recovered.Option);
        Assert.Equal(4, model.MessageCounts[^1]);
        Assert.Equal(0, decider.HistoryGeneration);

        // 5..83: push past 80 pairs so compaction runs once and keeps system + 60 latest pairs.
        for (int turn = 5; turn <= 83; turn++)
        {
            StrategicVerdict step = await decider.DecideAsync(Netrunner.Core.PlayerSide.Corp, $"Turn {turn}", 2, CancellationToken.None);
            Assert.Equal(1, step.Option);
        }
        Assert.Equal(1, decider.HistoryGeneration);

        StrategicVerdict afterCompact = await decider.DecideAsync(Netrunner.Core.PlayerSide.Corp, "Turn 84", 2, CancellationToken.None);
        Assert.Equal(1, afterCompact.Option);
        Assert.Equal(1 + 60 * 2 + 1, model.MessageCounts[^1]);
        Assert.Equal("system", model.LastFirstRole);
    }

    [Fact]
    public async Task StatefulAgentUsesDeltaGlossaryAndOmitsRecentChoices()
    {
        if (CardDataResource.EmbeddedMode != CardDataResource.OfficialMode) return;
        var model = new StatefulTestModel();
        LlmOpponentAgent? corp = null;
        var game = new LadderGame("llm-vs-standard-stateful-test", "gateway-quick-and-dirty~gateway-party-hard", 7UL, "llm", "standard");
        LadderGameResult result = await RatingLadder.PlayAsync(game, RatingLadder.DefaultActionCap, _ => { },
            (entrant, side, definition) => entrant == "llm"
                ? corp = LlmOpponentAgent.Create(side, definition, model, LlmPlayerOpponent.Sampling, settings: LlmPlayerOpponent.Settings, shortlist: LlmPlayerOpponent.Shortlist)
                : RatingLadder.CreateAgent(entrant, side, definition));

        Assert.Null(result.Error);
        Assert.False(result.Capped);
        Assert.NotNull(corp);
        Assert.True(model.Prompts.Count > 5);
        Assert.True(model.MessageCounts[^1] > model.MessageCounts[0]);
        Assert.Contains("Cards in view:", model.Prompts[0], StringComparison.Ordinal);
        Assert.All(model.Prompts, prompt => Assert.DoesNotContain("Your recent choices:", prompt, StringComparison.Ordinal));
        Assert.Contains(model.Prompts.Skip(1), prompt => !prompt.Contains("Cards in view:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task StatefulSessionRecoversFromContextOverflowAndAdaptsCap()
    {
        // Simulates a tight-context server that rejects requests with more than 12 messages (system + 5 pairs + user).
        var model = new TightContextModel(maxMessages: 12);
        var decider = new ModelDecider(model, new LlmSampling(),
            settings: new ModelDeciderSettings(MaxToolCalls: 0, CardText: false, StructuredAnswer: true, StatefulSession: true));

        for (int turn = 1; turn <= 12; turn++)
        {
            StrategicVerdict verdict = await decider.DecideAsync(Netrunner.Core.PlayerSide.Corp, $"Turn {turn}", 2, CancellationToken.None);
            Assert.Equal(1, verdict.Option);
            Assert.Null(verdict.Failure);
        }
        // Only the first overflow hit the server error; after adapting the cap, subsequent turns compacted proactively.
        Assert.Equal(1, model.Overflows);
        Assert.True(decider.HistoryGeneration >= 1);
    }

    [Fact]
    public async Task OverflowRetryRebuildsFullVisibleGlossaryBeforeRetrying()
    {
        if (CardDataResource.EmbeddedMode != CardDataResource.OfficialMode) return;
        // Force overflow on the 4th stateful turn (system + 3 pairs + user = 8 messages > 6).
        var model = new TightContextModel(maxMessages: 6);
        var game = new LadderGame("llm-vs-standard-overflow-glossary", "gateway-quick-and-dirty~gateway-party-hard", 7UL, "llm", "standard");
        LadderGameResult result = await RatingLadder.PlayAsync(game, RatingLadder.DefaultActionCap, _ => { },
            (entrant, side, definition) => entrant == "llm"
                ? LlmOpponentAgent.Create(side, definition, model, LlmPlayerOpponent.Sampling, settings: LlmPlayerOpponent.Settings, shortlist: LlmPlayerOpponent.Shortlist)
                : RatingLadder.CreateAgent(entrant, side, definition));

        Assert.Null(result.Error);
        Assert.True(model.Overflows >= 1);
        Assert.NotEmpty(model.RetryPrompts);
        // The overflow retry itself must re-include the full visible card glossary ("Cards in view:").
        Assert.All(model.RetryPrompts, prompt => Assert.Contains("Cards in view:", prompt, StringComparison.Ordinal));
    }

    [Fact]
    public async Task CorpRunRezOptionAsksModelDuringRunTimingWindows()
    {
        if (CardDataResource.EmbeddedMode != CardDataResource.OfficialMode) return;
        var model = new StatefulTestModel();
        LlmOpponentAgent? corp = null;
        var game = new LadderGame("llm-vs-standard-run-rez-test", "gateway-quick-and-dirty~gateway-party-hard", 7UL, "llm", "standard");
        LadderGameResult result = await RatingLadder.PlayAsync(game, RatingLadder.DefaultActionCap, _ => { },
            (entrant, side, definition) => entrant == "llm"
                ? corp = LlmOpponentAgent.Create(side, definition, model, LlmPlayerOpponent.Sampling, settings: LlmPlayerOpponent.Settings,
                    shortlist: LlmPlayerOpponent.Shortlist, askRunRezzes: true)
                : RatingLadder.CreateAgent(entrant, side, definition));

        Assert.Null(result.Error);
        Assert.False(result.Capped);
        Assert.NotNull(corp);
        string[] runRezPrompts = [.. model.Prompts.Where(prompt => prompt.Contains("Corp rez window during a run", StringComparison.Ordinal))];
        Assert.NotEmpty(runRezPrompts);
        Assert.All(runRezPrompts, prompt =>
        {
            Assert.Contains("Active run on ", prompt, StringComparison.Ordinal);
            Assert.Contains("Pass", prompt, StringComparison.OrdinalIgnoreCase);
        });
    }

    /// <summary>Always picks the last option offered, and keeps how many there were.</summary>
    private sealed class LastOptionDecider : IStrategicDecider
    {
        public List<int> Offered { get; } = [];

        public Task<StrategicVerdict> DecideAsync(Netrunner.Core.PlayerSide side, string request, int options, CancellationToken cancellationToken)
        {
            Offered.Add(options);
            return Task.FromResult(new StrategicVerdict(options, "last", null));
        }
    }

    /// <summary>Calls the tool "look" once with each given argument text, then answers option 1.</summary>
    private sealed class ToolCallingModel(params string[] arguments) : ILlmChatClient
    {
        private int _calls;

        public List<string> ToolReplies { get; } = [];

        public Task<LlmChatResponse> CompleteAsync(LlmChatRequest request, CancellationToken cancellationToken = default)
        {
            if (request.Messages[^1].Role == "tool") ToolReplies.Add(request.Messages[^1].Content!);
            LlmChatMessage message = _calls < arguments.Length
                ? new LlmChatMessage("assistant", null, [new LlmToolCall($"call-{_calls}", "look", arguments[_calls++])])
                : new LlmChatMessage("assistant", "{\"option\": 1, \"reason\": \"done looking\"}");
            return Task.FromResult(new LlmChatResponse(message, "stop", new LlmUsage(10, 5)));
        }
    }

    /// <summary>Throws a context-length HTTP error whenever a request exceeds <paramref name="maxMessages"/>.</summary>
    private sealed class TightContextModel(int maxMessages) : ILlmChatClient
    {
        private bool _justOverflowed;

        public int Overflows { get; private set; }
        public List<string> RetryPrompts { get; } = [];

        public Task<LlmChatResponse> CompleteAsync(LlmChatRequest request, CancellationToken cancellationToken = default)
        {
            if (request.Messages.Count > maxMessages)
            {
                Overflows++;
                _justOverflowed = true;
                throw new HttpRequestException("The model server answered 400: request exceeds the available context size");
            }
            if (_justOverflowed)
            {
                RetryPrompts.Add(request.Messages[^1].Content!);
                _justOverflowed = false;
            }
            return Task.FromResult(new LlmChatResponse(new LlmChatMessage("assistant", "{\"option\": 1, \"reason\": \"ok\"}"), "stop", new LlmUsage(10, 5)));
        }
    }

    /// <summary>Records message counts and latest user prompts for stateful-session tests.</summary>
    private sealed class StatefulTestModel : ILlmChatClient
    {
        public string NextOutcome { get; set; } = "ok";
        public List<int> MessageCounts { get; } = [];
        public List<string> Prompts { get; } = [];
        public string? LastFirstRole { get; private set; }

        public Task<LlmChatResponse> CompleteAsync(LlmChatRequest request, CancellationToken cancellationToken = default)
        {
            MessageCounts.Add(request.Messages.Count);
            LastFirstRole = request.Messages[0].Role;
            Prompts.Add(request.Messages[^1].Content!);
            if (NextOutcome == "throw") throw new HttpRequestException("Simulated outage.");
            string answer = NextOutcome == "invalid"
                ? "{\"option\": 99, \"reason\": \"out of range\"}"
                : "{\"option\": 1, \"reason\": \"ok\"}";
            return Task.FromResult(new LlmChatResponse(new LlmChatMessage("assistant", answer), "stop", new LlmUsage(10, 5)));
        }
    }

    /// <summary>
    /// Answers in a fixed cycle: the last option, a malformed answer and then the first option, an option
    /// out of range twice (the heuristic's choice stands), and a server error (likewise).
    /// </summary>
    private sealed class ScriptedModel : ILlmChatClient
    {
        private int _calls;

        public List<string> Requests { get; } = [];

        public Task<LlmChatResponse> CompleteAsync(LlmChatRequest request, CancellationToken cancellationToken = default)
        {
            string prompt = request.Messages.Last(message => message.Role == "user").Content!;
            if (!prompt.StartsWith("That wasn't", StringComparison.Ordinal)) Requests.Add(prompt);
            int options = request.Messages.First(message => message.Role == "user").Content!
                .Split('\n').Count(line => line.Length > 2 && char.IsAsciiDigit(line[0]) && line.Contains(". ", StringComparison.Ordinal));
            string answer = (_calls++ % 6) switch
            {
                0 => $"{{\"option\": {options}, \"reason\": \"the last one\"}}",
                1 => "no idea",
                2 => "{\"option\": 1, \"reason\": \"the first one\"}",
                3 or 4 => "{\"option\": 999}",
                _ => throw new HttpRequestException("The server is down."),
            };
            return Task.FromResult(new LlmChatResponse(new LlmChatMessage("assistant", answer), "stop", new LlmUsage(10, 5)));
        }
    }
}
