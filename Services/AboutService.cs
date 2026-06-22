using GetToKnowZaid.Models;
using Microsoft.Data.Sqlite;
using OpenAI;
using OpenAI.Chat;
using OpenAI.Embeddings;
using System.Text;

namespace GetToKnowZaid.Services
{
    public class AboutService
    {
        private const int MaxHistoryMessages = 20;

        private readonly ChatClient _chatClient;
        private readonly EmbeddingClient _embeddingClient;
        private readonly string _aboutPath;
        private readonly string _dbPath;
        private readonly string _promptLogDir;

        public AboutService(IConfiguration config)
        {
            var apiKey = config["OpenAI:ApiKey"];

            if (string.IsNullOrWhiteSpace(apiKey))
                throw new InvalidOperationException("Missing OpenAI:ApiKey in configuration.");

            var client = new OpenAIClient(apiKey);

            _chatClient = client.GetChatClient("gpt-4o-mini");
            _embeddingClient = client.GetEmbeddingClient("text-embedding-3-small");

            _aboutPath = Path.Combine(Directory.GetCurrentDirectory(), "Data", "about.txt");
            _dbPath = Path.Combine(Directory.GetCurrentDirectory(), "Data", "embeddings.db");
            _promptLogDir = Path.Combine(Directory.GetCurrentDirectory(), "Data", "prompt-logs");

            Directory.CreateDirectory(_promptLogDir);

            InitializeDatabase();
            LoadPolicyIntoDatabaseAsync().Wait();
        }

        private void InitializeDatabase()
        {
            using var conn = new SqliteConnection($"Data Source={_dbPath}");
            conn.Open();

            var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS PolicyChunks (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Text TEXT NOT NULL,
                    Embedding BLOB NOT NULL
                );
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
                );";
            cmd.ExecuteNonQuery();
        }

        private async Task LoadPolicyIntoDatabaseAsync()
        {
            var policyText = await File.ReadAllTextAsync(_aboutPath);
            var chunks = SplitIntoChunks(policyText, 500);

            using var conn = new SqliteConnection($"Data Source={_dbPath}");
            conn.Open();

            foreach (var chunk in chunks)
            {
                var checkCmd = conn.CreateCommand();

                checkCmd.CommandText = "SELECT COUNT(*) FROM PolicyChunks WHERE Text = $text";

                checkCmd.Parameters.AddWithValue("$text", chunk);

                bool exists = Convert.ToInt32(checkCmd.ExecuteScalar()) > 0;

                if (exists) continue;

                try
                {
                    var embeddingResult = await _embeddingClient.GenerateEmbeddingAsync(chunk);

                    float[] vector = embeddingResult.Value.ToFloats().ToArray();

                    var insertComand = conn.CreateCommand();

                    insertComand.CommandText = "INSERT INTO PolicyChunks (Text, Embedding) VALUES ($text, $embedding)";

                    insertComand.Parameters.AddWithValue("$text", chunk);
                    insertComand.Parameters.AddWithValue("$embedding", FloatArrayToBytes(vector));

                    insertComand.ExecuteNonQuery();
                }
                catch (Exception ex)
                {
                    Console.WriteLine(ex.Message);
                }
            }
        }

        public async Task<ChatResponse> GetChatAnswerAsync(string question, string? conversationId)
        {
            conversationId = EnsureConversation(conversationId);

            var queryEmbedding = await _embeddingClient.GenerateEmbeddingAsync(question);
            var queryVector = queryEmbedding.Value.ToFloats().ToArray();

            var topChunks = GetTopChunks(queryVector, 3);
            var context = string.Join("\n\n", topChunks);

            var history = GetConversationHistory(conversationId, MaxHistoryMessages);

            List<ChatMessage> messages =
            [
                ChatMessage.CreateSystemMessage(
                    "You are a helpful assistant that answers questions about Zaid Sanaullah. " +
                    "Use the provided profile context and the conversation history. " +
                    "If the answer is not in the context, say you do not have that information."),
                ChatMessage.CreateUserMessage(
                    $"Use the following profile context when answering:\n\n{context}")
            ];

            foreach (var (role, content) in history)
            {
                messages.Add(role == "user"
                    ? ChatMessage.CreateUserMessage(content)
                    : ChatMessage.CreateAssistantMessage(content));
            }

            messages.Add(ChatMessage.CreateUserMessage(question));

            var response = await _chatClient.CompleteChatAsync(messages);
            var answer = response.Value.Content[0].Text.Trim();

            await LogTurnToMarkdownAsync(
                conversationId,
                question,
                topChunks,
                messages,
                answer);

            SaveMessage(conversationId, "user", question);
            SaveMessage(conversationId, "assistant", answer);

            return new ChatResponse(conversationId, answer);
        }

        private string EnsureConversation(string? conversationId)
        {
            if (!string.IsNullOrWhiteSpace(conversationId) && ConversationExists(conversationId))
                return conversationId;

            var newId = Guid.NewGuid().ToString();
            using var conn = new SqliteConnection($"Data Source={_dbPath}");
            conn.Open();

            var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO Conversations (Id, CreatedAt) VALUES ($id, $createdAt)";
            cmd.Parameters.AddWithValue("$id", newId);
            cmd.Parameters.AddWithValue("$createdAt", DateTime.UtcNow.ToString("o"));
            cmd.ExecuteNonQuery();

            return newId;
        }

        private bool ConversationExists(string conversationId)
        {
            using var conn = new SqliteConnection($"Data Source={_dbPath}");
            conn.Open();

            var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM Conversations WHERE Id = $id";
            cmd.Parameters.AddWithValue("$id", conversationId);

            return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
        }

        private List<(string Role, string Content)> GetConversationHistory(string conversationId, int maxMessages)
        {
            using var conn = new SqliteConnection($"Data Source={_dbPath}");
            conn.Open();

            var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT Role, Content FROM ConversationMessages
                WHERE ConversationId = $conversationId
                ORDER BY Id DESC
                LIMIT $limit";
            cmd.Parameters.AddWithValue("$conversationId", conversationId);
            cmd.Parameters.AddWithValue("$limit", maxMessages);

            var messages = new List<(string Role, string Content)>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                messages.Add((reader.GetString(0), reader.GetString(1)));

            messages.Reverse();
            return messages;
        }

        private void SaveMessage(string conversationId, string role, string content)
        {
            using var conn = new SqliteConnection($"Data Source={_dbPath}");
            conn.Open();

            var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO ConversationMessages (ConversationId, Role, Content, CreatedAt)
                VALUES ($conversationId, $role, $content, $createdAt)";
            cmd.Parameters.AddWithValue("$conversationId", conversationId);
            cmd.Parameters.AddWithValue("$role", role);
            cmd.Parameters.AddWithValue("$content", content);
            cmd.Parameters.AddWithValue("$createdAt", DateTime.UtcNow.ToString("o"));
            cmd.ExecuteNonQuery();
        }

        private async Task LogTurnToMarkdownAsync(
            string conversationId,
            string question,
            List<string> topChunks,
            List<ChatMessage> messages,
            string answer)
        {
            var logPath = Path.Combine(_promptLogDir, $"{conversationId}.md");
            var turnNumber = GetConversationHistory(conversationId, int.MaxValue).Count / 2 + 1;
            var isNewFile = !File.Exists(logPath);

            var builder = new StringBuilder();

            if (isNewFile)
            {
                builder.AppendLine($"# OpenAI Prompt Log");
                builder.AppendLine();
                builder.AppendLine($"- Conversation ID: `{conversationId}`");
                builder.AppendLine($"- Model: `gpt-4o-mini`");
                builder.AppendLine($"- Embedding model: `text-embedding-3-small`");
                builder.AppendLine();
            }

            builder.AppendLine($"## Turn {turnNumber} — {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");
            builder.AppendLine();
            builder.AppendLine("### User question");
            builder.AppendLine();
            builder.AppendLine(question);
            builder.AppendLine();
            builder.AppendLine("### Retrieved chunks");
            builder.AppendLine();

            if (topChunks.Count == 0)
            {
                builder.AppendLine("_No chunks retrieved._");
            }
            else
            {
                for (var i = 0; i < topChunks.Count; i++)
                {
                    builder.AppendLine($"#### Chunk {i + 1}");
                    builder.AppendLine();
                    builder.AppendLine("```text");
                    builder.AppendLine(topChunks[i]);
                    builder.AppendLine("```");
                    builder.AppendLine();
                }
            }

            builder.AppendLine("### Messages sent to OpenAI");
            builder.AppendLine();

            foreach (var message in messages)
            {
                builder.AppendLine($"#### {GetMessageRole(message)}");
                builder.AppendLine();
                builder.AppendLine("```text");
                builder.AppendLine(GetMessageContent(message));
                builder.AppendLine("```");
                builder.AppendLine();
            }

            builder.AppendLine("### Assistant response");
            builder.AppendLine();
            builder.AppendLine("```text");
            builder.AppendLine(answer);
            builder.AppendLine("```");
            builder.AppendLine();
            builder.AppendLine("---");
            builder.AppendLine();

            await File.AppendAllTextAsync(logPath, builder.ToString());
        }

        private static string GetMessageRole(ChatMessage message) => message switch
        {
            SystemChatMessage => "system",
            UserChatMessage => "user",
            AssistantChatMessage => "assistant",
            _ => message.GetType().Name
        };

        private static string GetMessageContent(ChatMessage message) => message switch
        {
            SystemChatMessage systemMessage => string.Join(
                "\n",
                systemMessage.Content.Select(part => part.Text)),
            UserChatMessage userMessage => string.Join(
                "\n",
                userMessage.Content.Select(part => part.Text)),
            AssistantChatMessage assistantMessage => string.Join(
                "\n",
                assistantMessage.Content.Select(part => part.Text)),
            _ => message.ToString() ?? string.Empty
        };

        private List<string> GetTopChunks(float[] queryEmbedding, int topN)
        {
            using var conn = new SqliteConnection($"Data Source={_dbPath}");
            conn.Open();

            var selectCmd = conn.CreateCommand();

            selectCmd.CommandText = "SELECT Text, Embedding FROM PolicyChunks";

            using var reader = selectCmd.ExecuteReader();

            var scoredChunks = new List<(string Text, double Score)>();

            while (reader.Read())
            {
                var text = reader.GetString(0);
                var embeddingBytes = (byte[])reader["Embedding"];
                var embedding = BytesToFloatArray(embeddingBytes);

                var similarity = CosineSimilarity(embedding, queryEmbedding);
                scoredChunks.Add((text, similarity));
            }

            return scoredChunks
                .OrderByDescending(x => x.Score)
                .Take(topN)
                .Select(x => x.Text)
                .ToList();
        }

        private static IEnumerable<string> SplitIntoChunks(string text, int maxLength)
        {
            for (int i = 0; i < text.Length; i += maxLength)
                yield return text.Substring(i, Math.Min(maxLength, text.Length - i));
        }

        private static double CosineSimilarity(float[] v1, float[] v2)
        {
            double dot = 0.0, mag1 = 0.0, mag2 = 0.0;
            for (int i = 0; i < v1.Length; i++)
            {
                dot += v1[i] * v2[i];
                mag1 += v1[i] * v1[i];
                mag2 += v2[i] * v2[i];
            }
            return dot / (Math.Sqrt(mag1) * Math.Sqrt(mag2));
        }

        private static byte[] FloatArrayToBytes(float[] array)
        {
            var bytes = new byte[array.Length * sizeof(float)];
            Buffer.BlockCopy(array, 0, bytes, 0, bytes.Length);
            return bytes;
        }

        private static float[] BytesToFloatArray(byte[] bytes)
        {
            var floats = new float[bytes.Length / sizeof(float)];

            Buffer.BlockCopy(bytes, 0, floats, 0, bytes.Length);
            return floats;
        }
    }
}
