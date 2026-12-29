using ZaidProfileRag.Services;

namespace ZaidProfileRag.Tests;

public class ProfileChunkerTests
{
    private static string AboutPath =>
        Path.Combine(AppContext.BaseDirectory, "Data", "about.txt");

    [Fact]
    public void ComputeVersionHash_IsStableForIdenticalText()
    {
        const string text = "Contact:\nZaid\n\nSummary:\nBackend engineer.";
        var hash1 = ProfileChunker.ComputeVersionHash(text);
        var hash2 = ProfileChunker.ComputeVersionHash(text);

        Assert.Equal(hash1, hash2);
        Assert.False(string.IsNullOrWhiteSpace(hash1));
    }

    [Fact]
    public void ComputeVersionHash_NormalizesCrLf()
    {
        var lf = ProfileChunker.ComputeVersionHash("Summary:\nLine");
        var crlf = ProfileChunker.ComputeVersionHash("Summary:\r\nLine");

        Assert.Equal(lf, crlf);
    }

    [Theory]
    [InlineData("Current role at Turing?", "Current role at Turing")]
    [InlineData("Terminal Bench dates at Turing?", "Terminal Bench dates at Turing")]
    [InlineData("MCP", "Model Context Protocol")]
    public void ProfileQuestions_KeepRoleAndTechnologyContext(string question, string expected)
    {
        Assert.Contains(expected, AboutService.NormalizeProfileQuestion(question));
    }

    [Theory]
    [InlineData("RL Engineer (Reinforcement Learning), November 2026 to Present", "mock MCP connectors")]
    [InlineData("Terminal Bench Pod Lead, August 2026 to October 2026", "six engineers")]
    [InlineData("Lead Backend Engineer, UI Gyms, January 2026 to July 2026", "Gunicorn")]
    public void Split_TuringRolesKeepDatesAndWorkTogether(string role, string detail)
    {
        var chunks = ProfileChunker.Split(File.ReadAllText(AboutPath));
        Assert.Contains(chunks, chunk => chunk.Contains("Turing - " + role) && chunk.Contains(detail));
    }

    [Fact]
    public void Split_EmptyInput_ReturnsNoChunks()
    {
        Assert.Empty(ProfileChunker.Split(""));
        Assert.Empty(ProfileChunker.Split("   "));
    }

    [Fact]
    public void Split_AboutTxt_ContainsExpectedSectionsAndRespectsMaxLength()
    {
        Assert.True(File.Exists(AboutPath), $"Missing test profile file at {AboutPath}");

        var aboutText = File.ReadAllText(AboutPath);
        var chunks = ProfileChunker.Split(aboutText);

        Assert.NotEmpty(chunks);

        var oversized = chunks.Count(chunk => chunk.Length > ProfileChunker.DefaultMaxLength + 50);
        Assert.Equal(0, oversized);

        Assert.Contains(chunks, chunk =>
            chunk.Contains("Building with the Claude API", StringComparison.OrdinalIgnoreCase)
            || chunk.Contains("PSEB", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(chunks, chunk =>
            chunk.Contains("SOLID", StringComparison.OrdinalIgnoreCase)
            || chunk.Contains(".NET Platform Knowledge", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(chunks, chunk =>
            chunk.Contains("MeshLogix", StringComparison.OrdinalIgnoreCase)
            || chunk.Contains("Turing", StringComparison.OrdinalIgnoreCase));
    }
}
