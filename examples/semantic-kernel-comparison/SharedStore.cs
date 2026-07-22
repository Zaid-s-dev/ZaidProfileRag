using Microsoft.Data.Sqlite;

namespace SemanticKernelComparison;

/// <summary>
/// SQLite helpers mirroring examples/python-comparison/shared_store.py.
/// </summary>
internal static class SharedStore
{
    public const int MaxHistoryMessages = 20;

    public static SqliteConnection Connect(string dbPath)
    {
        var conn = new SqliteConnection($"Data Source={dbPath}");
        conn.Open();
        return conn;
    }

    public static void EnsureSchema(SqliteConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText =
            """
            CREATE TABLE IF NOT EXISTS Conversations (
                Id TEXT PRIMARY KEY,
                CreatedAt TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS ConversationMessages (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                ConversationId TEXT NOT NULL,
                Role TEXT NOT NULL,
                Content TEXT NOT NULL,
                CreatedAt TEXT NOT NULL,
                FOREIGN KEY (ConversationId) REFERENCES Conversations(Id)
            );
            """;
        cmd.ExecuteNonQuery();
    }

    public static string EnsureConversation(SqliteConnection conn, string? conversationId)
    {
        if (!string.IsNullOrWhiteSpace(conversationId))
        {
            using var check = conn.CreateCommand();
            check.CommandText = "SELECT COUNT(*) FROM Conversations WHERE Id = $id";
            check.Parameters.AddWithValue("$id", conversationId);
            if (Convert.ToInt32(check.ExecuteScalar()) > 0)
                return conversationId;
        }

        var newId = Guid.NewGuid().ToString();
        using var insert = conn.CreateCommand();
        insert.CommandText = "INSERT INTO Conversations (Id, CreatedAt) VALUES ($id, $createdAt)";
        insert.Parameters.AddWithValue("$id", newId);
        insert.Parameters.AddWithValue("$createdAt", DateTime.UtcNow.ToString("O"));
        insert.ExecuteNonQuery();
        return newId;
    }

    public static List<(string Role, string Content)> LoadHistory(
        SqliteConnection conn,
        string conversationId)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText =
            """
            SELECT Role, Content FROM ConversationMessages
            WHERE ConversationId = $conversationId
            ORDER BY Id DESC
            LIMIT $limit
            """;
        cmd.Parameters.AddWithValue("$conversationId", conversationId);
        cmd.Parameters.AddWithValue("$limit", MaxHistoryMessages);

        var rows = new List<(string Role, string Content)>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            rows.Add((reader.GetString(0), reader.GetString(1)));

        rows.Reverse();
        return rows;
    }

    public static void SaveMessage(
        SqliteConnection conn,
        string conversationId,
        string role,
        string content)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText =
            """
            INSERT INTO ConversationMessages (ConversationId, Role, Content, CreatedAt)
            VALUES ($conversationId, $role, $content, $createdAt)
            """;
        cmd.Parameters.AddWithValue("$conversationId", conversationId);
        cmd.Parameters.AddWithValue("$role", role);
        cmd.Parameters.AddWithValue("$content", content);
        cmd.Parameters.AddWithValue("$createdAt", DateTime.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public static List<string> GetTopChunks(
        SqliteConnection conn,
        float[] queryEmbedding,
        int topN = 3)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Text, Embedding FROM PolicyChunks";

        var scored = new List<(string Text, double Score)>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var text = reader.GetString(0);
            var blob = (byte[])reader[1];
            var vector = BytesToFloatArray(blob);
            scored.Add((text, CosineSimilarity(queryEmbedding, vector)));
        }

        return scored
            .OrderByDescending(item => item.Score)
            .Take(topN)
            .Select(item => item.Text)
            .ToList();
    }

    private static double CosineSimilarity(float[] left, float[] right)
    {
        if (left.Length == 0 || right.Length == 0 || left.Length != right.Length)
            return 0;

        double dot = 0;
        double magLeft = 0;
        double magRight = 0;
        for (var i = 0; i < left.Length; i++)
        {
            dot += left[i] * right[i];
            magLeft += left[i] * left[i];
            magRight += right[i] * right[i];
        }

        var denom = Math.Sqrt(magLeft) * Math.Sqrt(magRight);
        return denom == 0 ? 0 : dot / denom;
    }

    private static float[] BytesToFloatArray(byte[] bytes)
    {
        var floats = new float[bytes.Length / sizeof(float)];
        Buffer.BlockCopy(bytes, 0, floats, 0, bytes.Length);
        return floats;
    }
}
