namespace GetToKnowZaid.Services;

internal static class OpenAiApiKeyResolver
{
    public static string? Resolve(IConfiguration config)
    {
        foreach (var candidate in GetCandidates(config))
        {
            if (string.IsNullOrWhiteSpace(candidate))
                continue;

            if (candidate.StartsWith("@Microsoft.KeyVault(", StringComparison.OrdinalIgnoreCase))
                return null;

            return candidate;
        }

        return null;
    }

    public static bool HasUnresolvedKeyVaultReference(IConfiguration config) =>
        GetCandidates(config).Any(candidate =>
            candidate?.StartsWith("@Microsoft.KeyVault(", StringComparison.OrdinalIgnoreCase) == true);

    private static IEnumerable<string?> GetCandidates(IConfiguration config) =>
    [
        config["OpenAI:ApiKey"],
        Environment.GetEnvironmentVariable("OpenAI__ApiKey"),
        Environment.GetEnvironmentVariable("OpenAI_ApiKey"),
        Environment.GetEnvironmentVariable("OPENAI_API_KEY"),
    ];
}
