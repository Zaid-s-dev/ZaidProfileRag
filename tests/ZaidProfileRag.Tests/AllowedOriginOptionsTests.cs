using ZaidProfileRag.Constants;

namespace ZaidProfileRag.Tests;

public class AllowedOriginOptionsTests
{
    [Fact]
    public void Contains_AllowsConfiguredProductionOrigin()
    {
        var options = new AllowedOriginOptions([SiteOrigins.Production]);

        Assert.True(options.Contains(SiteOrigins.Production));
        Assert.True(options.Contains(SiteOrigins.Production + "/"));
        Assert.True(options.Contains(SiteOrigins.Production + "/#about"));
    }

    [Fact]
    public void Contains_RejectsMissingEvilAndNonHttpSchemes()
    {
        var options = new AllowedOriginOptions([SiteOrigins.Production]);

        Assert.False(options.Contains(null));
        Assert.False(options.Contains(""));
        Assert.False(options.Contains("https://evil.example"));
        Assert.False(options.Contains("ftp://zaid-s-dev.azurewebsites.net"));
        Assert.False(options.Contains("not-a-url"));
    }

    [Fact]
    public void Contains_LoopbackOnlyWhenEnabled()
    {
        var prodOnly = new AllowedOriginOptions([SiteOrigins.Production], allowLoopback: false);
        Assert.False(prodOnly.Contains("http://localhost:5169"));

        var withLoopback = new AllowedOriginOptions([SiteOrigins.Production], allowLoopback: true);
        Assert.True(withLoopback.Contains("http://localhost:5169"));
        Assert.True(withLoopback.Contains("http://127.0.0.1:5169"));
    }

    [Fact]
    public void Normalize_TrimsTrailingSlash()
    {
        Assert.Equal(
            "https://zaid-s-dev.azurewebsites.net",
            AllowedOriginOptions.Normalize(" https://zaid-s-dev.azurewebsites.net/ "));
    }
}
