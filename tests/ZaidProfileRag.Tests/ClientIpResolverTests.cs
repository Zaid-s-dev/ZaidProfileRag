using System.Net;
using Microsoft.AspNetCore.Http;
using ZaidProfileRag.Services;

namespace ZaidProfileRag.Tests;

public class ClientIpResolverTests
{
    [Fact]
    public void GetClientIpAddress_ReturnsRemoteIpAddress()
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.10");

        Assert.Equal("203.0.113.10", ClientIpResolver.GetClientIpAddress(context));
    }

    [Fact]
    public void GetClientIpAddress_NullRemote_ReturnsUnknown()
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = null;

        Assert.Equal("unknown", ClientIpResolver.GetClientIpAddress(context));
    }

    [Fact]
    public void GetClientIpAddress_IgnoresSpoofedXForwardedFor()
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("198.51.100.20");
        context.Request.Headers["X-Forwarded-For"] = "1.2.3.4, 198.51.100.20";

        Assert.Equal("198.51.100.20", ClientIpResolver.GetClientIpAddress(context));
    }
}
