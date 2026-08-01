namespace ZaidProfileRag.Services;

/// <summary>
/// Resolves the client IP used for rate-limit partitioning.
/// Prefer <see cref="ConnectionInfo.RemoteIpAddress"/> after UseForwardedHeaders (ForwardLimit=1)
/// so callers cannot rotate partitions via a spoofed X-Forwarded-For prefix.
/// </summary>
public static class ClientIpResolver
{
    public static string GetClientIpAddress(HttpContext httpContext) =>
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
