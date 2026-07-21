using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace GetToKnowZaid.Services;

/// <summary>
/// Section-aware profile chunking for RAG ingest. Offline-safe (no OpenAI).
/// </summary>
public static class ProfileChunker
{
    /// <summary>Bump when chunk boundaries change so hash-gated ingest rebuilds.</summary>
    public const string ChunkerVersion = "section-v1";

    public const int DefaultMaxLength = 1200;

    private static readonly string[] SectionPrefixes =
    [
        "Contact:",
        "Hiring / Rates",
        "Summary:",
        "Core Skills:",
        "Integrations / Practices:",
        ".NET Platform Knowledge",
        "SOLID Principles",
        "Design Patterns",
        "Architecture and layering",
        "ASP.NET Core / API best practices",
        "How this maps to Zaid",
        "RAG / AI Systems Experience:",
        "Experience:",
        "Client Feedback",
        "Education:",
        "Certifications and Registrations:",
        "Expertise mapping"
    ];

    public static string ComputeVersionHash(string aboutText)
    {
        var payload = ChunkerVersion + "\n" + aboutText.Replace("\r\n", "\n");
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static IReadOnlyList<string> Split(string text, int maxLength = DefaultMaxLength)
    {
        var normalized = text.Replace("\r\n", "\n").Trim();
        if (string.IsNullOrWhiteSpace(normalized))
            return [];

        var paragraphs = normalized.Split(
            "\n\n",
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var chunks = new List<string>();
        var current = new StringBuilder();
        string? currentSection = null;

        foreach (var paragraph in paragraphs)
        {
            var section = GetSectionKey(paragraph);
            foreach (var part in SplitLongParagraph(paragraph, maxLength))
            {
                var partSection = section ?? GetSectionKey(part) ?? currentSection;

                if (current.Length == 0)
                {
                    current.Append(part);
                    currentSection = partSection;
                    continue;
                }

                var sectionChanged = partSection is not null
                    && currentSection is not null
                    && !string.Equals(partSection, currentSection, StringComparison.Ordinal);

                if (sectionChanged || current.Length + 2 + part.Length > maxLength)
                {
                    chunks.Add(current.ToString());
                    current.Clear();
                    current.Append(part);
                    currentSection = partSection;
                    continue;
                }

                current.AppendLine();
                current.AppendLine();
                current.Append(part);
            }
        }

        if (current.Length > 0)
            chunks.Add(current.ToString());

        return chunks
            .Where(chunk => !string.IsNullOrWhiteSpace(chunk))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    private static string? GetSectionKey(string paragraph)
    {
        var firstLine = paragraph.Split('\n', 2)[0].Trim();

        if (Regex.IsMatch(firstLine, @"^\d+\)\s"))
            return "cert:" + firstLine;

        foreach (var prefix in SectionPrefixes)
        {
            if (firstLine.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                || paragraph.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return prefix;
            }
        }

        if (firstLine.EndsWith(':') && firstLine.Length <= 80)
            return firstLine;

        return null;
    }

    private static IEnumerable<string> SplitLongParagraph(string paragraph, int maxLength)
    {
        var start = 0;

        while (start < paragraph.Length)
        {
            var remainingLength = paragraph.Length - start;

            if (remainingLength <= maxLength)
            {
                yield return paragraph[start..].Trim();
                yield break;
            }

            var splitAt = paragraph.LastIndexOf(' ', start + maxLength, maxLength);
            if (splitAt <= start)
                splitAt = start + maxLength;

            yield return paragraph[start..splitAt].Trim();
            start = splitAt;

            while (start < paragraph.Length && char.IsWhiteSpace(paragraph[start]))
                start++;
        }
    }
}
