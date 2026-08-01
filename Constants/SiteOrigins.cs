namespace ZaidProfileRag.Constants;

/// <summary>Canonical public site origin(s) used for CORS and ask/transcribe/warmup origin checks.</summary>
public static class SiteOrigins
{
    public const string Production = "https://zaid-s-dev.azurewebsites.net";
}

public sealed class AllowedOriginOptions
{
    public AllowedOriginOptions(IReadOnlyList<string> origins, bool allowLoopback = false)
    {
        Origins = origins
            .Where(static o => !string.IsNullOrWhiteSpace(o))
            .Select(Normalize)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        AllowLoopback = allowLoopback;
    }

    public IReadOnlyList<string> Origins { get; }

    /// <summary>When true (Development only), any localhost / 127.0.0.1 / ::1 origin is allowed.</summary>
    public bool AllowLoopback { get; }

    public bool Contains(string? originOrUrl)
    {
        if (string.IsNullOrWhiteSpace(originOrUrl))
            return false;

        if (!Uri.TryCreate(originOrUrl, UriKind.Absolute, out var uri))
            return false;

        if (uri.Scheme is not ("http" or "https"))
            return false;

        if (AllowLoopback && IsLoopbackHost(uri.Host))
            return true;

        var origin = Normalize($"{uri.Scheme}://{uri.Authority}");
        return Origins.Any(allowed => string.Equals(allowed, origin, StringComparison.OrdinalIgnoreCase));
    }

    public static string Normalize(string value) => value.Trim().TrimEnd('/');

    public static bool IsLoopbackHost(string host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
        || string.Equals(host, "127.0.0.1", StringComparison.OrdinalIgnoreCase)
        || string.Equals(host, "::1", StringComparison.OrdinalIgnoreCase)
        || string.Equals(host, "[::1]", StringComparison.OrdinalIgnoreCase);
}
