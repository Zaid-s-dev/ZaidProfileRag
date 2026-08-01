using ZaidProfileRag.Services;

namespace ZaidProfileRag.Tests;

public class BuildFtsQueryTests
{
    [Fact]
    public void BuildFtsQuery_EmptyOrWhitespace_ReturnsEmpty()
    {
        Assert.Equal(string.Empty, AboutService.BuildFtsQuery(""));
        Assert.Equal(string.Empty, AboutService.BuildFtsQuery("   "));
        Assert.Equal(string.Empty, AboutService.BuildFtsQuery("a"));
    }

    [Fact]
    public void BuildFtsQuery_TokenizesQuotesAndJoinsWithOr()
    {
        var fts = AboutService.BuildFtsQuery("PSEB freelancer registration SOLID DI lifetimes");

        Assert.False(string.IsNullOrWhiteSpace(fts));
        Assert.Contains("pseb", fts, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(" OR ", fts, StringComparison.Ordinal);
        Assert.Contains("\"pseb\"", fts, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"\"", fts, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildFtsQuery_StripsEmbeddedQuotesFromTokens()
    {
        var fts = AboutService.BuildFtsQuery("say \"hello\" world");

        Assert.Contains("\"hello\"", fts, StringComparison.Ordinal);
        Assert.DoesNotContain("\"\"hello\"\"", fts, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildFtsQuery_KeepsCsharpToken()
    {
        var fts = AboutService.BuildFtsQuery("C# backend");

        Assert.Contains("\"c#\"", fts, StringComparison.Ordinal);
        Assert.Contains("\"backend\"", fts, StringComparison.Ordinal);
    }
}
