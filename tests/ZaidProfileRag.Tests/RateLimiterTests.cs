using System.Threading.RateLimiting;
using ZaidProfileRag.Services;
using Microsoft.AspNetCore.Http;
using System.Net;

namespace ZaidProfileRag.Tests;

public class RateLimiterTests
{
    private static FixedWindowRateLimiterOptions ProductionLikeOptions(int permitLimit = 3) =>
        new()
        {
            PermitLimit = Math.Max(1, permitLimit),
            Window = TimeSpan.FromSeconds(60),
            QueueLimit = 0,
        };

    [Fact]
    public void FixedWindow_DeniesAfterPermitLimit()
    {
        const int permitLimit = 3;
        using var limiter = new FixedWindowRateLimiter(ProductionLikeOptions(permitLimit));

        for (var i = 0; i < permitLimit; i++)
        {
            using var lease = limiter.AttemptAcquire();
            Assert.True(lease.IsAcquired, $"Expected acquire {i + 1} to succeed");
        }

        using var denied = limiter.AttemptAcquire();
        Assert.False(denied.IsAcquired);
    }

    [Fact]
    public void FixedWindow_SeparatePartitionKeysDoNotShareBudget()
    {
        const int permitLimit = 2;
        var options = ProductionLikeOptions(permitLimit);

        using var limiterA = new FixedWindowRateLimiter(options);
        using var limiterB = new FixedWindowRateLimiter(options);

        for (var i = 0; i < permitLimit; i++)
        {
            using var lease = limiterA.AttemptAcquire();
            Assert.True(lease.IsAcquired);
        }

        using var deniedA = limiterA.AttemptAcquire();
        Assert.False(deniedA.IsAcquired);

        using var stillOkB = limiterB.AttemptAcquire();
        Assert.True(stillOkB.IsAcquired);
    }

    [Fact]
    public void PartitionKey_UsesClientIpResolver()
    {
        var contextA = new DefaultHttpContext();
        contextA.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.1");
        contextA.Request.Headers["X-Forwarded-For"] = "9.9.9.9";

        var contextB = new DefaultHttpContext();
        contextB.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.2");

        var keyA = ClientIpResolver.GetClientIpAddress(contextA);
        var keyB = ClientIpResolver.GetClientIpAddress(contextB);

        Assert.Equal("203.0.113.1", keyA);
        Assert.Equal("203.0.113.2", keyB);
        Assert.NotEqual(keyA, keyB);
    }
}
