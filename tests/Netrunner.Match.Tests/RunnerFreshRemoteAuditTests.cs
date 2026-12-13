using Netrunner.AI;
using Netrunner.Core;
using Xunit;

namespace Netrunner.Match.Tests;

/// <summary>
/// The fresh-remote audit (N1): at the first Runner action of the turn after the Corp rooted a card in a remote, the card
/// is still face-down and unadvanced, the run model says whether the Runner could have checked it, and the audit records
/// whether the Runner ran it and (for agendas) whether it was stolen — ground truth the Runner never sees.
/// </summary>
public sealed class RunnerFreshRemoteAuditTests
{
    [Fact]
    public async Task AuditIsDeterministicWorkerInvariantAndSelfConsistent()
    {
        // The developer decks have no agendas, but the scripted Corp roots its Nico Campaign in a remote every time it can,
        // and the random Runner sometimes runs it, so the audit sees both checked and missed opportunities.
        List<(LadderSavedGame Game, FullMatchDefinition Definition)> games = [];
        for (ulong seed = 1; seed <= 4; seed++)
        {
            FullMatchDefinition definition = FullMatchDefinition.Developer(seed);
            FullMatchResult result = await FullMatchRunner.RunAsync(definition, 3000,
                new ScriptedAgent(CorpRoots), new RandomLegalAgent(seed + 1000), verify: false);
            games.Add((new LadderSavedGame(new LadderGame($"fresh-{seed}", RulesFuzzRunner.DeveloperContentId, seed, "scripted", "random"),
                0.5, false, result.Replay), definition));
        }

        FreshRemoteReport report = RunnerFreshRemoteAudit.Audit(games, workers: 1);
        Assert.Equal(4, report.Games);
        Assert.True(report.Opportunities >= 1, "No fresh-remote opportunities in four developer games.");

        // The report doesn't depend on the worker count, and auditing the same game twice gives the same opportunities.
        AssertSameReport(report, RunnerFreshRemoteAudit.Audit(games, workers: 4));
        foreach ((LadderSavedGame game, FullMatchDefinition definition) in games)
            Assert.Equal(RunnerFreshRemoteAudit.AuditGame(game, definition), RunnerFreshRemoteAudit.AuditGame(game, definition));

        // The splits cover every opportunity exactly once, and the derived counts never exceed their parents.
        Assert.Equal(report.Opportunities, report.BareAll.Opportunities + report.IcedAll.Opportunities);
        Assert.True(report.BareAffordable.Opportunities <= report.BareAll.Opportunities);
        Assert.True(report.IcedAffordable.Opportunities <= report.IcedAll.Opportunities);
        Assert.True(report.Checked <= report.Opportunities);
        Assert.True(report.AgendasChecked <= report.Agendas);
        Assert.True(report.AgendasStolen <= report.Agendas);
        Assert.All(report.MissedAffordable, opportunity =>
        {
            Assert.True(opportunity.Affordable);
            Assert.False(opportunity.Checked);
        });

        // Every opportunity is internally consistent: bare means no ICE, and the ground-truth flags stay within their bounds.
        List<FreshRemoteOpportunity> all = [];
        foreach ((LadderSavedGame game, FullMatchDefinition definition) in games) all.AddRange(RunnerFreshRemoteAudit.AuditGame(game, definition));
        Assert.Equal(report.Opportunities, all.Count);
        foreach (FreshRemoteOpportunity opportunity in all)
        {
            Assert.Equal(opportunity.IceCount == 0, opportunity.Bare);
            Assert.True(opportunity.Grip >= 0 && opportunity.RunnerCredits >= 0);
            Assert.False(opportunity.Stolen && !opportunity.IsAgenda);
        }
    }

    [Fact]
    public async Task ARootedRemoteIsFoundAndUncheckedWhenTheRunnerNeverRuns()
    {
        // The Corp roots Nico Campaign in a new remote every time it can; the Runner only ends its turn, so every fresh
        // opportunity is missed.
        FullMatchDefinition definition = FullMatchDefinition.Developer(7);
        FullMatchResult result = await FullMatchRunner.RunAsync(definition, 3000,
            new ScriptedAgent(CorpRoots), new ScriptedAgent(RunnerPasses), verify: false);
        IReadOnlyList<FreshRemoteOpportunity> opportunities = RunnerFreshRemoteAudit.AuditGame(
            new LadderSavedGame(new LadderGame("fresh-scripted", RulesFuzzRunner.DeveloperContentId, 7, "scripted", "scripted"),
                0.5, false, result.Replay), definition);

        Assert.True(opportunities.Count >= 1, "The scripted Corp never rooted a remote.");
        Assert.All(opportunities, opportunity =>
        {
            Assert.False(opportunity.Checked);
            Assert.False(opportunity.Stolen);
            Assert.Equal(0, opportunity.IceCount); // a brand-new remote has no ICE
            Assert.True(opportunity.Bare);
        });
    }

    /// <summary>Compares two reports by content; record equality would reference-compare the list fields.</summary>
    private static void AssertSameReport(FreshRemoteReport expected, FreshRemoteReport actual)
    {
        Assert.Equal(expected.Games, actual.Games);
        Assert.Equal(expected.Opportunities, actual.Opportunities);
        Assert.Equal(expected.Checked, actual.Checked);
        Assert.Equal(expected.Agendas, actual.Agendas);
        Assert.Equal(expected.AgendasChecked, actual.AgendasChecked);
        Assert.Equal(expected.AgendasStolen, actual.AgendasStolen);
        Assert.Equal(expected.BareAll, actual.BareAll);
        Assert.Equal(expected.BareAffordable, actual.BareAffordable);
        Assert.Equal(expected.IcedAll, actual.IcedAll);
        Assert.Equal(expected.IcedAffordable, actual.IcedAffordable);
        Assert.Equal(expected.ByRunnerDeck, actual.ByRunnerDeck);
        Assert.Equal(expected.MissedAffordable, actual.MissedAffordable);
    }

    private static LegalAction? CorpRoots(IReadOnlyList<LegalAction> actions) =>
        actions.FirstOrDefault(action => action.Parameters is InstallCardParameters
        { DestinationKind: InstallDestinationKind.ServerRoot, CreateNewRemote: true })
        ?? actions.FirstOrDefault(action => action.Kind == ActionKind.EndTurn);

    private static LegalAction? RunnerPasses(IReadOnlyList<LegalAction> actions) =>
        actions.FirstOrDefault(action => action.Kind == ActionKind.EndTurn);

    private sealed class ScriptedAgent(Func<IReadOnlyList<LegalAction>, LegalAction?> choose) : IGameAgent
    {
        public ValueTask<ActionId> ChooseActionAsync(Observation observation, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(observation);
            cancellationToken.ThrowIfCancellationRequested();
            if (observation.LegalActions.Count == 0)
                throw new InvalidOperationException("The engine requested a decision with no legal actions.");
            LegalAction pick = choose(observation.LegalActions)
                ?? observation.LegalActions.FirstOrDefault(action => !RandomLegalAgent.IsPassLike(action.Kind))
                ?? observation.LegalActions[^1];
            return ValueTask.FromResult(pick.Id);
        }
    }
}
