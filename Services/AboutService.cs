using GetToKnowZaid.Models;
using Microsoft.Data.Sqlite;
using OpenAI;
using OpenAI.Chat;
using OpenAI.Embeddings;
using System.Runtime.CompilerServices;
using System.Text;

namespace GetToKnowZaid.Services
{
    public class AboutService
    {
        private const int MaxHistoryMessages = 20;
        private const int RetrievalChunkMaxLength = 1200;
        private const int RetrievalChunkCount = 4;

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
            var chunks = SplitIntoChunks(policyText, RetrievalChunkMaxLength)
                .Distinct()
                .ToList();
            var currentChunkTexts = chunks.ToHashSet(StringComparer.Ordinal);

            using var conn = new SqliteConnection($"Data Source={_dbPath}");
            conn.Open();

            var dedupeCmd = conn.CreateCommand();
            dedupeCmd.CommandText = @"
                DELETE FROM PolicyChunks
                WHERE Id NOT IN (
                    SELECT MIN(Id)
                    FROM PolicyChunks
                    GROUP BY Text
                )";
            dedupeCmd.ExecuteNonQuery();

            var selectCmd = conn.CreateCommand();
            selectCmd.CommandText = "SELECT Text FROM PolicyChunks";

            var existingChunkTexts = new HashSet<string>(StringComparer.Ordinal);
            using (var reader = selectCmd.ExecuteReader())
            {
                while (reader.Read())
                    existingChunkTexts.Add(reader.GetString(0));
            }

            foreach (var staleChunk in existingChunkTexts.Except(currentChunkTexts))
            {
                var deleteCmd = conn.CreateCommand();
                deleteCmd.CommandText = "DELETE FROM PolicyChunks WHERE Text = $text";
                deleteCmd.Parameters.AddWithValue("$text", staleChunk);
                deleteCmd.ExecuteNonQuery();
            }

            foreach (var chunk in chunks)
            {
                if (existingChunkTexts.Contains(chunk)) continue;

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

        public async IAsyncEnumerable<ChatStreamUpdate> StreamChatAnswerAsync(
            string question,
            string? conversationId,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var prepared = await PrepareChatTurnAsync(question, conversationId, cancellationToken);
            conversationId = prepared.ConversationId;

            yield return new ChatStreamUpdate(conversationId, null);

            var answerBuilder = new StringBuilder();

            await foreach (var update in _chatClient
                .CompleteChatStreamingAsync(prepared.Messages, cancellationToken: cancellationToken))
            {
                foreach (var contentPart in update.ContentUpdate)
                {
                    if (string.IsNullOrEmpty(contentPart.Text))
                    {
                        continue;
                    }

                    answerBuilder.Append(contentPart.Text);
                    yield return new ChatStreamUpdate(null, contentPart.Text);
                }
            }

            var answer = answerBuilder.ToString().Trim();

            await LogTurnToMarkdownAsync(
                conversationId,
                question,
                prepared.RetrievalQuery,
                prepared.TopChunks,
                prepared.Messages,
                answer);

            SaveMessage(conversationId, "user", question);
            SaveMessage(conversationId, "assistant", answer);
        }

        private async Task<PreparedChatTurn> PrepareChatTurnAsync(
            string question,
            string? conversationId,
            CancellationToken cancellationToken)
        {
            conversationId = EnsureConversation(conversationId);

            var history = GetConversationHistory(conversationId, MaxHistoryMessages);
            var retrievalQuery = await BuildRetrievalQueryAsync(question, history);

            var queryEmbedding = await _embeddingClient.GenerateEmbeddingAsync(retrievalQuery, cancellationToken: cancellationToken);
            var queryVector = queryEmbedding.Value.ToFloats().ToArray();

            var topChunks = GetTopChunks(queryVector, RetrievalChunkCount);
            var context = string.Join("\n\n", topChunks);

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

            return new PreparedChatTurn(conversationId, retrievalQuery, topChunks, messages);
        }

        private sealed record PreparedChatTurn(
            string ConversationId,
            string RetrievalQuery,
            List<string> TopChunks,
            List<ChatMessage> Messages);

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

        private async Task<string> BuildRetrievalQueryAsync(
            string question,
            List<(string Role, string Content)> history)
        {
            if (history.Count == 0)
                return question;

            var historyText = string.Join(
                "\n",
                history.Select(message => $"{message.Role}: {message.Content}"));

            List<ChatMessage> rewriteMessages =
            [
                ChatMessage.CreateSystemMessage(
                    "Rewrite the user's latest question into a standalone search query for retrieving relevant profile documents. " +
                    "Resolve pronouns and vague references using the conversation history. " +
                    "Return only the rewritten query."),
                ChatMessage.CreateUserMessage(
                    $"Conversation history:\n{historyText}\n\nLatest question: {question}")
            ];

            var response = await _chatClient.CompleteChatAsync(rewriteMessages);
            var rewritten = response.Value.Content[0].Text.Trim();

            return string.IsNullOrWhiteSpace(rewritten) ? question : rewritten;
        }

        private async Task LogTurnToMarkdownAsync(
            string conversationId,
            string question,
            string retrievalQuery,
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
            builder.AppendLine("### Retrieval query");
            builder.AppendLine();
            builder.AppendLine(retrievalQuery);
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
            var normalizedText = text.Replace("\r\n", "\n").Trim();

            if (string.IsNullOrWhiteSpace(normalizedText))
                yield break;

            var currentChunk = new StringBuilder();
            var paragraphs = normalizedText.Split(
                "\n\n",
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            foreach (var paragraph in paragraphs)
            {
                foreach (var part in SplitLongParagraph(paragraph, maxLength))
                {
                    if (currentChunk.Length == 0)
                    {
                        currentChunk.Append(part);
                        continue;
                    }

                    if (currentChunk.Length + 2 + part.Length <= maxLength)
                    {
                        currentChunk.AppendLine();
                        currentChunk.AppendLine();
                        currentChunk.Append(part);
                        continue;
                    }

                    yield return currentChunk.ToString();
                    currentChunk.Clear();
                    currentChunk.Append(part);
                }
            }

            if (currentChunk.Length > 0)
                yield return currentChunk.ToString();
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
