namespace ZaidProfileRag.Services;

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

    public static void LogConfigurationPresence(IConfiguration config, ILogger logger)
    {
        logger.LogInformation(
            "OpenAI key sources: OpenAI:ApiKey={Nested}, OpenAI_ApiKey config={Flat}, " +
            "env OpenAI_ApiKey={EnvSingle}, env OpenAI__ApiKey={EnvDouble}, env OPENAI_API_KEY={EnvStd}",
            Describe(config["OpenAI:ApiKey"]),
            Describe(config["OpenAI_ApiKey"]),
            Describe(Environment.GetEnvironmentVariable("OpenAI_ApiKey")),
            Describe(Environment.GetEnvironmentVariable("OpenAI__ApiKey")),
            Describe(Environment.GetEnvironmentVariable("OPENAI_API_KEY")));
    }

    private static IEnumerable<string?> GetCandidates(IConfiguration config) =>
    [
        config["OpenAI:ApiKey"],
        config["OpenAI_ApiKey"],
        config["OPENAI_API_KEY"],
        Environment.GetEnvironmentVariable("OpenAI__ApiKey"),
        Environment.GetEnvironmentVariable("OpenAI_ApiKey"),
        Environment.GetEnvironmentVariable("OPENAI_API_KEY"),
    ];

    private static string Describe(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "missing"
        : value.StartsWith("@Microsoft.KeyVault(", StringComparison.OrdinalIgnoreCase) ? "keyvault-ref"
        : "set";
}
