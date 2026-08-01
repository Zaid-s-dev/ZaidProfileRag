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
