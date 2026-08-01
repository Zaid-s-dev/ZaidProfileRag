using ZaidProfileRag.Services;

namespace ZaidProfileRag;

internal static class OfflineProfileVerification
{
    public static int Run(string contentRoot)
    {
        var aboutPath = Path.Combine(contentRoot, "Data", "about.txt");
        if (!File.Exists(aboutPath))
        {
            Console.Error.WriteLine($"Missing profile file: {aboutPath}");
            return 1;
        }

        var aboutText = File.ReadAllText(aboutPath);
        var hash1 = ProfileChunker.ComputeVersionHash(aboutText);
        var hash2 = ProfileChunker.ComputeVersionHash(aboutText);
        if (!string.Equals(hash1, hash2, StringComparison.Ordinal))
        {
            Console.Error.WriteLine("Hash gate failed: identical about.txt produced different hashes.");
            return 1;
        }

        var chunks = ProfileChunker.Split(aboutText);
        if (chunks.Count == 0)
        {
            Console.Error.WriteLine("Chunker produced zero chunks.");
            return 1;
        }

        var oversized = chunks.Count(chunk => chunk.Length > ProfileChunker.DefaultMaxLength + 50);
        if (oversized > 0)
        {
            Console.Error.WriteLine($"Chunker produced {oversized} oversized chunks.");
            return 1;
        }

        var hasCert = chunks.Any(chunk =>
            chunk.Contains("Building with the Claude API", StringComparison.OrdinalIgnoreCase)
            || chunk.Contains("PSEB", StringComparison.OrdinalIgnoreCase));
        var hasDotNet = chunks.Any(chunk =>
            chunk.Contains("SOLID", StringComparison.OrdinalIgnoreCase)
            || chunk.Contains(".NET Platform Knowledge", StringComparison.OrdinalIgnoreCase));
        var hasExperience = chunks.Any(chunk =>
            chunk.Contains("MeshLogix", StringComparison.OrdinalIgnoreCase)
            || chunk.Contains("Turing", StringComparison.OrdinalIgnoreCase));

        if (!hasCert || !hasDotNet || !hasExperience)
        {
            Console.Error.WriteLine("Chunker missing expected cert, .NET, or experience content.");
            return 1;
        }

        var fts = AboutService.BuildFtsQuery("PSEB freelancer registration SOLID DI lifetimes");
        if (string.IsNullOrWhiteSpace(fts) || !fts.Contains("pseb", StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine($"FTS query builder failed: '{fts}'");
            return 1;
        }

        Console.WriteLine("Offline profile verification passed.");
        Console.WriteLine($"- Chunker version: {ProfileChunker.ChunkerVersion}");
        Console.WriteLine($"- Version hash: {hash1}");
        Console.WriteLine($"- Chunk count: {chunks.Count}");
        Console.WriteLine($"- Sample FTS query: {fts}");
        return 0;
    }
}
