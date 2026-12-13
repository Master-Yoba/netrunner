using System.Text.Json;
using Xunit;

namespace Netrunner.Cli.Tests;

/// <summary>
/// The fresh-remote audit command: a read-only measure over saved ladder games, so it rejects bad arguments and games it
/// can't replay with exit 2, and reports the totals, splits, deck breakdown and missed examples otherwise.
/// </summary>
public sealed class AiFreshRemoteCommandTests
{
    [Fact]
    public void RequiresAnExistingGamesDirectory()
    {
        Assert.Equal(2, Run(out _, out _, []));
        Assert.Equal(2, Run(out _, out _, ["ai-fresh-remote"]));
        Assert.Equal(2, Run(out _, out _, ["ai-fresh-remote", "--json"]));
        Assert.Equal(2, Run(out _, out _, ["ai-fresh-remote", Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}")]));
    }

    [Theory]
    [InlineData("--workers", "0")]
    [InlineData("--workers", "65")]
    [InlineData("--examples", "-1")]
    [InlineData("--examples", "not-a-number")]
    [InlineData("--elsewhere", "1")]
    public void InvalidArgumentsExitWithTwo(string option, string value)
    {
        string directory = NewGamesDirectory();
        try
        {
            Assert.Equal(2, Run(out _, out _, ["ai-fresh-remote", directory, option, value]));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void UnreplayableGamesExitWithTwo()
    {
        string directory = NewGamesDirectory();
        try
        {
            File.WriteAllText(Path.Combine(directory, "broken.json"), "{ this is not a saved game");
            Assert.Equal(2, Run(out _, out _, ["ai-fresh-remote", directory]));
            Assert.Equal(2, Run(out _, out _, ["ai-fresh-remote", directory, "--json"]));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void SavedLadderGamesAuditInBothFormats()
    {
        // --save-games insists on a new directory, so the ladder creates it under a fresh base.
        string baseDirectory = Path.Combine(Path.GetTempPath(), $"netrunner-fresh-remote-{Guid.NewGuid():N}");
        string saved = Path.Combine(baseDirectory, "saved");
        try
        {
            int ladderExit = CliCommands.Run(["ai-ladder", "--content", "developer", "--entrants", "random,contract",
                "--seeds-per-pairing", "1", "--bootstrap", "0", "--workers", "2", "--save-games", saved],
                TextWriter.Null, TextWriter.Null);
            Assert.True(ladderExit is 0 or 1);
            int fileCount = Directory.GetFiles(saved, "*.json").Length;
            Assert.True(fileCount > 0);

            using StringWriter json = new();
            using StringWriter jsonError = new();
            Assert.Equal(0, CliCommands.Run(["ai-fresh-remote", saved, "--workers", "2", "--json"], json, jsonError));
            using JsonDocument report = JsonDocument.Parse(json.ToString());
            JsonElement root = report.RootElement;
            Assert.Equal("ok", root.GetProperty("status").GetString());
            Assert.Equal(fileCount, root.GetProperty("games").GetInt32());
            foreach (string property in new[] { "opportunities", "checked", "checkRate", "agendas", "agendasChecked", "agendasStolen" })
                Assert.True(root.TryGetProperty(property, out _), $"Missing '{property}'.");
            Assert.True(root.GetProperty("bare").TryGetProperty("all", out _) && root.GetProperty("bare").TryGetProperty("affordable", out _));
            Assert.True(root.GetProperty("iced").TryGetProperty("all", out _) && root.GetProperty("iced").TryGetProperty("affordable", out _));
            int opportunities = root.GetProperty("opportunities").GetInt32();
            Assert.Equal(opportunities, root.GetProperty("bare").GetProperty("all").GetProperty("opportunities").GetInt32()
                + root.GetProperty("iced").GetProperty("all").GetProperty("opportunities").GetInt32());
            JsonElement[] examples = [.. root.GetProperty("examples").EnumerateArray()];
            Assert.True(examples.Length <= 5);
            foreach (JsonElement example in examples)
                foreach (string property in new[] { "gameId", "sequence", "runnerDeck", "corpDeck", "server", "iceCount", "runnerCredits", "grip", "isAgenda" })
                    Assert.True(example.TryGetProperty(property, out _), $"Missing example '{property}'.");

            using StringWriter text = new();
            using StringWriter textError = new();
            Assert.Equal(0, CliCommands.Run(["ai-fresh-remote", saved], text, textError));
            string lines = text.ToString();
            Assert.Contains("ai-fresh-remote directory=", lines, StringComparison.Ordinal);
            Assert.Contains("opportunities=", lines, StringComparison.Ordinal);
            Assert.Contains("bare all=", lines, StringComparison.Ordinal);
            Assert.Contains("iced all=", lines, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(baseDirectory)) Directory.Delete(baseDirectory, true);
        }
    }

    private static int Run(out StringWriter output, out StringWriter error, string[] args)
    {
        output = new StringWriter();
        error = new StringWriter();
        return CliCommands.Run(args, output, error);
    }

    private static string NewGamesDirectory()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"netrunner-fresh-remote-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return directory;
    }
}
