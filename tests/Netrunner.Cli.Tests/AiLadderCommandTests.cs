using System.Text.Json;
using Xunit;

namespace Netrunner.Cli.Tests;

public sealed class AiLadderCommandTests
{
    [Fact]
    public void DeveloperLadderReportsRatingsForBothSeats()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        int exitCode = CliCommands.Run(["ai-ladder", "--content", "developer", "--entrants", "random,contract",
            "--seeds-per-pairing", "2", "--bootstrap", "20", "--workers", "2", "--json"], output, error);

        Assert.True(exitCode is 0 or 1, error.ToString());
        using JsonDocument report = JsonDocument.Parse(output.ToString());
        Assert.Equal(8, report.RootElement.GetProperty("games").GetInt32());
        Assert.Equal(0, report.RootElement.GetProperty("errors").GetInt32());
        Assert.Equal(4, report.RootElement.GetProperty("ratings").GetArrayLength());
        Assert.Equal(2, report.RootElement.GetProperty("separations").GetArrayLength());
    }

    [Fact]
    public void UnverifiedLadderGamesMatchVerifiedOnesGameByGame()
    {
        JsonElement Results(string every)
        {
            using var output = new StringWriter();
            using var error = new StringWriter();
            int exitCode = CliCommands.Run(["ai-ladder", "--content", "developer", "--entrants", "random,standard",
                "--seeds-per-pairing", "2", "--bootstrap", "0", "--workers", "2", "--verify-replays-every", every, "--json"], output, error);
            Assert.True(exitCode is 0 or 1, error.ToString());
            using JsonDocument report = JsonDocument.Parse(output.ToString());
            return report.RootElement.Clone();
        }

        JsonElement checkedEvery = Results("1"), checkedSome = Results("3");
        Assert.Equal(8, checkedEvery.GetProperty("verifiedGames").GetInt32());
        Assert.Equal(3, checkedSome.GetProperty("verifiedGames").GetInt32());
        JsonElement[] every = [.. checkedEvery.GetProperty("results").EnumerateArray()];
        JsonElement[] some = [.. checkedSome.GetProperty("results").EnumerateArray()];
        Assert.Equal(every.Length, some.Length);
        for (int index = 0; index < every.Length; index++)
        {
            Assert.Equal(every[index].GetProperty("id").GetString(), some[index].GetProperty("id").GetString());
            Assert.Equal(every[index].GetProperty("actions").GetInt32(), some[index].GetProperty("actions").GetInt32());
            Assert.Equal(every[index].GetProperty("corpScore").GetDouble(), some[index].GetProperty("corpScore").GetDouble());
            Assert.False(string.IsNullOrEmpty(every[index].GetProperty("finalStateHash").GetString()));
            Assert.Equal(every[index].GetProperty("finalStateHash").GetString(), some[index].GetProperty("finalStateHash").GetString());
            Assert.Equal(index % 3 == 0, some[index].GetProperty("verified").GetBoolean());
        }
    }

    [Fact]
    public void ACappedGameIsAlwaysVerified()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        int exitCode = CliCommands.Run(["ai-ladder", "--content", "developer", "--entrants", "random,contract", "--seeds-per-pairing", "1",
            "--bootstrap", "0", "--action-cap", "20", "--verify-replays-every", "1000", "--json"], output, error);

        Assert.True(exitCode is 0 or 1, error.ToString());
        using JsonDocument report = JsonDocument.Parse(output.ToString());
        Assert.Equal(0, report.RootElement.GetProperty("errors").GetInt32());
        JsonElement[] results = [.. report.RootElement.GetProperty("results").EnumerateArray()];
        Assert.All(results, result => Assert.True(result.GetProperty("capped").GetBoolean()));
        Assert.All(results, result => Assert.True(result.GetProperty("verified").GetBoolean()));
        Assert.Equal(results.Length, report.RootElement.GetProperty("verifiedGames").GetInt32());
    }

    [Fact]
    public void ASingleEntrantPlaysASelfPlayBaseline()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        int exitCode = CliCommands.Run(["ai-ladder", "--content", "developer", "--entrants", "standard",
            "--seeds-per-pairing", "2", "--bootstrap", "0", "--workers", "2", "--json"], output, error);

        Assert.True(exitCode is 0 or 1, error.ToString());
        using JsonDocument report = JsonDocument.Parse(output.ToString());
        Assert.Equal(1, report.RootElement.GetProperty("entrants").GetArrayLength());
        Assert.Equal(2, report.RootElement.GetProperty("games").GetInt32());
        Assert.Equal(0, report.RootElement.GetProperty("errors").GetInt32());
        // One entrant per seat: two ratings, no differences to separate, and the (vacuous) order is separated.
        Assert.Equal(2, report.RootElement.GetProperty("ratings").GetArrayLength());
        Assert.Equal(0, report.RootElement.GetProperty("differences").GetArrayLength());
        Assert.Equal(2, report.RootElement.GetProperty("separations").GetArrayLength());
    }

    [Fact]
    public void ASingleEntrantCannotStopWhenClear()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        Assert.Equal(2, CliCommands.Run(["ai-ladder", "--content", "developer", "--entrants", "standard",
            "--deals", "2", "--stop-when-clear"], output, error));
    }

    [Theory]
    [InlineData("--verify-replays-every", "0")]
    [InlineData("--entrants", "")]
    [InlineData("--entrants", "random,random")]
    [InlineData("--entrants", "random,grandmaster")]
    [InlineData("--seeds-per-pairing", "0")]
    [InlineData("--content", "elsewhere")]
    public void InvalidLadderArgumentsExitWithTwo(string option, string value)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        Assert.Equal(2, CliCommands.Run(["ai-ladder", "--content", "developer", option, value], output, error));
    }

    /// <summary>Bot plan N2: the gate resamples deals, so it needs --deals and exactly two entrants to pair.</summary>
    [Fact]
    public void AGateNeedsDealsAndExactlyTwoEntrants()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        // No --deals.
        Assert.Equal(2, CliCommands.Run(["ai-ladder", "--content", "developer", "--entrants", "random,contract",
            "--target", "score"], output, error));
        // Three entrants.
        Assert.Equal(2, CliCommands.Run(["ai-ladder", "--content", "developer", "--entrants", "random,contract,standard",
            "--deals", "2", "--target", "score"], output, error));
        // One entrant.
        Assert.Equal(2, CliCommands.Run(["ai-ladder", "--content", "developer", "--entrants", "random",
            "--deals", "2", "--guard", "score=0.1"], output, error));
    }

    [Fact]
    public void InvalidGateArgumentsExitWithTwo()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        string[] paired = ["ai-ladder", "--content", "developer", "--entrants", "random,contract", "--deals", "2"];

        // An unknown fixed metric and an unknown lint id.
        Assert.Equal(2, CliCommands.Run([.. paired, "--target", "bogus"], output, error));
        Assert.Equal(2, CliCommands.Run([.. paired, "--target", "lint:not-a-lint"], output, error));
        // A negative tolerance and a missing one.
        Assert.Equal(2, CliCommands.Run([.. paired, "--guard", "score=-0.1"], output, error));
        Assert.Equal(2, CliCommands.Run([.. paired, "--guard", "score"], output, error));
        // --side on its own, and an unknown side.
        Assert.Equal(2, CliCommands.Run(["ai-ladder", "--content", "developer", "--side", "runner"], output, error));
        Assert.Equal(2, CliCommands.Run([.. paired, "--side", "both", "--target", "score"], output, error));
    }

    /// <summary>
    /// Bot plan N2 end to end on developer content: the gate reports one aligned line per target and
    /// guard in text and a gate object in JSON, and both carry the same verdict.
    /// </summary>
    [Fact]
    public void AGateIsReportedInTextAndJson()
    {
        using var textOutput = new StringWriter();
        using var textError = new StringWriter();
        int textExit = CliCommands.Run(["ai-ladder", "--content", "developer", "--entrants", "random,contract",
            "--deals", "2", "--bootstrap", "20", "--workers", "2", "--side", "corp", "--target", "score:higher",
            "--guard", "turns=100"], textOutput, textError);
        Assert.True(textExit is 0 or 1, textError.ToString());
        string text = textOutput.ToString();
        Assert.Contains("gate side=corp status=", text);
        Assert.Contains("target score", text);
        Assert.Contains("guard", text);
        Assert.Contains("turns", text);

        using var jsonOutput = new StringWriter();
        using var jsonError = new StringWriter();
        int jsonExit = CliCommands.Run(["ai-ladder", "--content", "developer", "--entrants", "random,contract",
            "--deals", "2", "--bootstrap", "20", "--workers", "2", "--target", "score:higher",
            "--guard", "turns=100", "--json"], jsonOutput, jsonError);
        Assert.True(jsonExit is 0 or 1, jsonError.ToString());
        using JsonDocument report = JsonDocument.Parse(jsonOutput.ToString());
        Assert.Equal(0, report.RootElement.GetProperty("errors").GetInt32());
        JsonElement gate = report.RootElement.GetProperty("gate");
        Assert.Equal(JsonValueKind.Object, gate.ValueKind);
        Assert.Equal("corp", gate.GetProperty("side").GetString());
        Assert.Equal("random", gate.GetProperty("baseline").GetString());
        Assert.Equal("contract", gate.GetProperty("candidate").GetString());
        bool passed = gate.GetProperty("passed").GetBoolean();
        JsonElement[] metrics = [.. gate.GetProperty("metrics").EnumerateArray()];
        Assert.Equal(2, metrics.Length);
        Assert.Equal("score", metrics[0].GetProperty("metric").GetString());
        Assert.Equal("higher", metrics[0].GetProperty("direction").GetString());
        Assert.Equal("turns", metrics[1].GetProperty("metric").GetString());
        Assert.Equal("lower", metrics[1].GetProperty("direction").GetString());
        // The text verdict and the JSON verdict agree.
        Assert.Contains($"status={(passed ? "pass" : "fail")}", text);
    }

    /// <summary>A plain ladder's JSON keeps its shape: the gate is null when no target or guard is asked for.</summary>
    [Fact]
    public void AGateIsAbsentFromJsonWithoutTargets()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        int exitCode = CliCommands.Run(["ai-ladder", "--content", "developer", "--entrants", "random,contract",
            "--seeds-per-pairing", "1", "--bootstrap", "0", "--workers", "2", "--json"], output, error);

        Assert.True(exitCode is 0 or 1, error.ToString());
        using JsonDocument report = JsonDocument.Parse(output.ToString());
        Assert.Equal(JsonValueKind.Null, report.RootElement.GetProperty("gate").ValueKind);
    }

    /// <summary>The gate uses the requested entrant order (first=baseline, second=candidate), even when reversed from EntrantOrder.</summary>
    [Fact]
    public void AGatePreservesRequestedBaselineAndCandidateOrder()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        int exitCode = CliCommands.Run(["ai-ladder", "--content", "developer", "--entrants", "contract,random",
            "--deals", "2", "--bootstrap", "20", "--workers", "2", "--target", "score", "--json"], output, error);

        Assert.True(exitCode is 0 or 1, error.ToString());
        using JsonDocument report = JsonDocument.Parse(output.ToString());
        JsonElement gate = report.RootElement.GetProperty("gate");
        Assert.Equal("contract", gate.GetProperty("baseline").GetString());
        Assert.Equal("random", gate.GetProperty("candidate").GetString());
    }

    [Fact]
    public void ReviewRequiresAnExistingSessionDirectory()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        Assert.Equal(2, CliCommands.Run(["ai-review"], output, error));
        Assert.Equal(2, CliCommands.Run(["ai-review", Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}")], output, error));
    }
}
