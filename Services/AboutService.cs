using ZaidProfileRag.Constants;
using ZaidProfileRag.Models;
using Microsoft.Data.Sqlite;
using OpenAI;
using OpenAI.Audio;
using OpenAI.Chat;
using OpenAI.Embeddings;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace ZaidProfileRag.Services
{
    public class AboutService
    {
        private readonly IConfiguration _config;
        private readonly ILogger<AboutService> _logger;
        private readonly string _aboutPath;
        private readonly string _dataRoot;
        private readonly string _profileDbPath;
        private readonly string _profileVersionPath;
        private readonly string _conversationsDbPath;
        private readonly bool _scopeGuardEnabled;
        private readonly SemaphoreSlim _readyLock = new(1, 1);

        private ChatClient? _chatClient;
        private EmbeddingClient? _embeddingClient;
        private AudioClient? _audioClient;
        private bool _ready;

        public AboutService(IConfiguration config, IWebHostEnvironment environment, ILogger<AboutService> logger)
        {
            _config = config;
            _logger = logger;

            _dataRoot = ResolveDataRoot(config);
            Directory.CreateDirectory(_dataRoot);

            _aboutPath = Path.Combine(environment.ContentRootPath, "Data", "about.txt");
            _profileDbPath = Path.Combine(_dataRoot, "profile-index.db");
            _profileVersionPath = Path.Combine(_dataRoot, "profile-index.version");
            _conversationsDbPath = Path.Combine(_dataRoot, "conversations.db");

            _scopeGuardEnabled = config.GetValue("ChatGuardrails:Enabled", true);

            _logger.LogInformation(
                "AboutService constructed (lazy). Data root: {DataRoot}",
                _dataRoot);
        }

        private static string ResolveDataRoot(IConfiguration config)
        {
            var configuredPath = config["Storage:DataPath"]
                ?? Environment.GetEnvironmentVariable("Storage__DataPath")
                ?? Environment.GetEnvironmentVariable("Storage_DataPath");
            if (!string.IsNullOrWhiteSpace(configuredPath))
                return Path.GetFullPath(configuredPath);

            var home = Environment.GetEnvironmentVariable("HOME");
            if (!string.IsNullOrWhiteSpace(home))
                return Path.Combine(home, "data");

            return Path.Combine(Directory.GetCurrentDirectory(), "Data");
        }

        private async Task EnsureReadyAsync(CancellationToken cancellationToken)
        {
            if (_ready)
                return;

            await _readyLock.WaitAsync(cancellationToken);
            try
            {
                if (_ready)
                    return;

                InitializeOpenAiClients();
                InitializeConversationsDatabase();
                await EnsureProfileIndexAsync(cancellationToken);

                var chunkCount = GetPolicyChunkCount();
                _logger.LogInformation("Profile chunk store contains {ChunkCount} embedded chunks.", chunkCount);

                _ready = true;
            }
            finally
            {
                _readyLock.Release();
            }
        }

        private void InitializeOpenAiClients()
        {
            if (_chatClient is not null && _embeddingClient is not null && _audioClient is not null)
                return;

            var apiKey = OpenAiApiKeyResolver.Resolve(_config);

            if (string.IsNullOrWhiteSpace(apiKey))
            {
                if (OpenAiApiKeyResolver.HasUnresolvedKeyVaultReference(_config))
                {
                    throw new InvalidOperationException(
                        "OpenAI API key Key Vault reference could not be resolved. " +
                        "Check the App Service managed identity and Key Vault secret permissions.");
                }

                throw new InvalidOperationException(
                    "Missing OpenAI API key. In Azure App Service, set application setting OpenAI_ApiKey or OpenAI__ApiKey.");
            }

            var client = new OpenAIClient(apiKey);
            _chatClient = client.GetChatClient(ChatSettings.ChatModel);
            _embeddingClient = client.GetEmbeddingClient(ChatSettings.EmbeddingModel);
            _audioClient = client.GetAudioClient(ChatSettings.TranscriptionModel);
        }

        private void InitializeConversationsDatabase()
        {
            using var conn = new SqliteConnection($"Data Source={_conversationsDbPath}");
            conn.Open();

            var cmd = conn.CreateCommand();
            cmd.CommandText = @"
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

            TryMigrateConversationsFromLegacyEmbeddingsDb(conn);
        }

        private void TryMigrateConversationsFromLegacyEmbeddingsDb(SqliteConnection conversationsConn)
        {
            var legacyPath = Path.Combine(_dataRoot, "embeddings.db");
            if (!File.Exists(legacyPath))
                return;

            var countCmd = conversationsConn.CreateCommand();
            countCmd.CommandText = "SELECT COUNT(*) FROM Conversations";
            if (Convert.ToInt32(countCmd.ExecuteScalar()) > 0)
                return;

            try
            {
                using var legacy = new SqliteConnection($"Data Source={legacyPath}");
                legacy.Open();

                var tableCheck = legacy.CreateCommand();
                tableCheck.CommandText =
                    "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='Conversations'";
                if (Convert.ToInt32(tableCheck.ExecuteScalar()) == 0)
                    return;

                using var tx = conversationsConn.BeginTransaction();

                var readConversations = legacy.CreateCommand();
                readConversations.CommandText = "SELECT Id, CreatedAt FROM Conversations";
                using (var reader = readConversations.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        var insert = conversationsConn.CreateCommand();
                        insert.Transaction = tx;
                        insert.CommandText =
                            "INSERT OR IGNORE INTO Conversations (Id, CreatedAt) VALUES ($id, $createdAt)";
                        insert.Parameters.AddWithValue("$id", reader.GetString(0));
                        insert.Parameters.AddWithValue("$createdAt", reader.GetString(1));
                        insert.ExecuteNonQuery();
                    }
                }

                var msgCheck = legacy.CreateCommand();
                msgCheck.CommandText =
                    "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='ConversationMessages'";
                if (Convert.ToInt32(msgCheck.ExecuteScalar()) > 0)
                {
                    var readMessages = legacy.CreateCommand();
                    readMessages.CommandText =
                        "SELECT ConversationId, Role, Content, CreatedAt FROM ConversationMessages";
                    using var reader = readMessages.ExecuteReader();
                    while (reader.Read())
                    {
                        var insert = conversationsConn.CreateCommand();
                        insert.Transaction = tx;
                        insert.CommandText = @"
                            INSERT INTO ConversationMessages (ConversationId, Role, Content, CreatedAt)
                            VALUES ($conversationId, $role, $content, $createdAt)";
                        insert.Parameters.AddWithValue("$conversationId", reader.GetString(0));
                        insert.Parameters.AddWithValue("$role", reader.GetString(1));
                        insert.Parameters.AddWithValue("$content", reader.GetString(2));
                        insert.Parameters.AddWithValue("$createdAt", reader.GetString(3));
                        insert.ExecuteNonQuery();
                    }
                }

                tx.Commit();
                _logger.LogInformation("Migrated conversations from legacy embeddings.db.");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not migrate conversations from legacy embeddings.db.");
            }
        }

        private async Task EnsureProfileIndexAsync(CancellationToken cancellationToken)
        {
            var aboutText = await File.ReadAllTextAsync(_aboutPath, cancellationToken);
            var expectedHash = ProfileChunker.ComputeVersionHash(aboutText);
            var chunkCount = GetPolicyChunkCount();
            var hasFts = ProfileIndexHasFts();

            if (chunkCount > 0
                && hasFts
                && File.Exists(_profileVersionPath)
                && string.Equals(
                    (await File.ReadAllTextAsync(_profileVersionPath, cancellationToken)).Trim(),
                    expectedHash,
                    StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation("Profile index up to date.");
                return;
            }

            _logger.LogInformation(
                "Rebuilding profile index (hash mismatch, missing FTS, or missing index). Chunks={ChunkCount}, HasFts={HasFts}",
                chunkCount,
                hasFts);
            try
            {
                await RebuildProfileIndexAsync(aboutText, expectedHash, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Profile index rebuild failed; chat will fall back to full about.txt when chunks are missing.");
            }
        }

        private async Task RebuildProfileIndexAsync(
            string aboutText,
            string expectedHash,
            CancellationToken cancellationToken)
        {
            var chunks = ProfileChunker.Split(aboutText, ProfileChunker.DefaultMaxLength);
            if (chunks.Count == 0)
            {
                _logger.LogWarning("No profile chunks produced from about.txt.");
                return;
            }

            InitializeOpenAiClients();
            if (_embeddingClient is null)
            {
                _logger.LogWarning("Cannot rebuild profile index without an OpenAI embedding client.");
                return;
            }

            var buildingPath = _profileDbPath + ".building";
            DeleteSqliteFiles(buildingPath);

            try
            {
                await using (var conn = new SqliteConnection($"Data Source={buildingPath}"))
                {
                    await conn.OpenAsync(cancellationToken);

                    var pragma = conn.CreateCommand();
                    pragma.CommandText = "PRAGMA journal_mode=DELETE;";
                    await pragma.ExecuteNonQueryAsync(cancellationToken);

                    var create = conn.CreateCommand();
                    create.CommandText = @"
                        CREATE TABLE PolicyChunks (
                            Id INTEGER PRIMARY KEY AUTOINCREMENT,
                            Text TEXT NOT NULL,
                            Embedding BLOB NOT NULL
                        );
                        CREATE VIRTUAL TABLE PolicyChunksFts USING fts5(
                            Text,
                            content='PolicyChunks',
                            content_rowid='Id'
                        );";
                    await create.ExecuteNonQueryAsync(cancellationToken);

                    _logger.LogInformation("Rebuilding profile index ({ChunkCount} chunks).", chunks.Count);

                    foreach (var chunk in chunks)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        try
                        {
                            var embeddingResult = await _embeddingClient.GenerateEmbeddingAsync(
                                chunk,
                                cancellationToken: cancellationToken);
                            var vector = embeddingResult.Value.ToFloats().ToArray();

                            var insert = conn.CreateCommand();
                            insert.CommandText =
                                "INSERT INTO PolicyChunks (Text, Embedding) VALUES ($text, $embedding)";
                            insert.Parameters.AddWithValue("$text", chunk);
                            insert.Parameters.AddWithValue("$embedding", FloatArrayToBytes(vector));
                            await insert.ExecuteNonQueryAsync(cancellationToken);

                            var rowId = conn.CreateCommand();
                            rowId.CommandText = "SELECT last_insert_rowid()";
                            var id = Convert.ToInt64(await rowId.ExecuteScalarAsync(cancellationToken));

                            var fts = conn.CreateCommand();
                            fts.CommandText =
                                "INSERT INTO PolicyChunksFts(rowid, Text) VALUES ($id, $text)";
                            fts.Parameters.AddWithValue("$id", id);
                            fts.Parameters.AddWithValue("$text", chunk);
                            await fts.ExecuteNonQueryAsync(cancellationToken);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex, "Failed to embed profile chunk during rebuild.");
                        }
                    }
                }

                ReplaceSqliteDatabase(buildingPath, _profileDbPath);
                await File.WriteAllTextAsync(_profileVersionPath, expectedHash, cancellationToken);
                _logger.LogInformation("Profile index rebuild complete.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Profile index rebuild failed.");
                DeleteSqliteFiles(buildingPath);
                throw;
            }
        }

        private static void ReplaceSqliteDatabase(string sourcePath, string destinationPath)
        {
            DeleteSqliteFiles(destinationPath + ".bak");

            if (File.Exists(destinationPath))
            {
                File.Replace(sourcePath, destinationPath, destinationPath + ".bak");
                DeleteSqliteFiles(destinationPath + ".bak");
            }
            else
            {
                File.Move(sourcePath, destinationPath);
            }

            DeleteSqliteFiles(sourcePath);
        }

        private static void DeleteSqliteFiles(string dbPath)
        {
            foreach (var path in new[] { dbPath, dbPath + "-wal", dbPath + "-shm" })
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
        }

        public async Task WarmupAsync(CancellationToken cancellationToken = default)
        {
            await EnsureReadyAsync(cancellationToken);
        }

        public async Task<string> TranscribeAudioAsync(
            byte[] audioBytes,
            string contentType,
            CancellationToken cancellationToken = default)
        {
            await EnsureReadyAsync(cancellationToken);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(ChatLimits.TranscriptionTimeoutSeconds));

            var filename = AudioUploadValidator.FilenameForContentType(contentType);
            await using var stream = new MemoryStream(audioBytes, writable: false);

            var options = new AudioTranscriptionOptions
            {
                ResponseFormat = AudioTranscriptionFormat.Simple,
            };

            var result = await _audioClient!.TranscribeAudioAsync(
                stream,
                filename,
                options,
                timeoutCts.Token);

            return AudioUploadValidator.SanitizeTranscript(result.Value.Text);
        }

        public async IAsyncEnumerable<ChatStreamUpdate> StreamChatAnswerAsync(
            string question,
            string? conversationId,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(ChatLimits.ChatTimeoutSeconds));
            var timedToken = timeoutCts.Token;

            await EnsureReadyAsync(timedToken);

            conversationId = EnsureConversation(conversationId);
            var history = GetConversationHistory(conversationId, ChatSettings.MaxHistoryMessages);

            yield return new ChatStreamUpdate(conversationId, null);

            var profileQuestion = NormalizeProfileQuestion(question);

            if (!await IsQuestionInScopeAsync(profileQuestion, history, timedToken))
            {
                yield return new ChatStreamUpdate(null, ChatPrompts.OutOfScopeMessage);
                SaveMessage(conversationId, "user", question);
                SaveMessage(conversationId, "assistant", ChatPrompts.OutOfScopeMessage);
                yield break;
            }

            var prepared = await PrepareChatTurnAsync(profileQuestion, history, timedToken);

            var answerBuilder = new StringBuilder();
            var options = new ChatCompletionOptions
            {
                MaxOutputTokenCount = ChatLimits.MaxOutputTokenCount,
            };

            await foreach (var update in _chatClient!
                .CompleteChatStreamingAsync(prepared.Messages, options, timedToken))
            {
                foreach (var contentPart in update.ContentUpdate)
                {
                    if (string.IsNullOrEmpty(contentPart.Text))
                        continue;

                    answerBuilder.Append(contentPart.Text);
                    yield return new ChatStreamUpdate(null, contentPart.Text);
                }
            }

            var answer = answerBuilder.ToString().Trim();

            SaveMessage(conversationId, "user", question);
            SaveMessage(conversationId, "assistant", answer);
        }

        private async Task<bool> IsQuestionInScopeAsync(
            string question,
            List<(string Role, string Content)> history,
            CancellationToken cancellationToken)
        {
            if (!_scopeGuardEnabled)
                return true;

            if (LooksLikeProfileSkillQuery(question) || LooksLikeHiringQuery(question))
                return true;

            var historySnippet = history.Count == 0
                ? "(none)"
                : string.Join(
                    "\n",
                    history.TakeLast(6).Select(message => $"{message.Role}: {message.Content}"));

            List<ChatMessage> messages =
            [
                ChatMessage.CreateSystemMessage(ChatPrompts.ScopeClassifierPrompt),
                ChatMessage.CreateUserMessage(
                    $"Conversation history:\n{historySnippet}\n\nLatest question:\n{question}")
            ];

            try
            {
                using var helperCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                helperCts.CancelAfter(TimeSpan.FromSeconds(ChatLimits.HelperLlmTimeoutSeconds));

                var response = await _chatClient!.CompleteChatAsync(
                    messages,
                    cancellationToken: helperCts.Token);
                var verdict = response.Value.Content[0].Text.Trim().ToUpperInvariant();
                var normalized = verdict.Replace("_", "", StringComparison.Ordinal)
                    .Replace("-", "", StringComparison.Ordinal)
                    .Replace(" ", "", StringComparison.Ordinal);

                var inScope = normalized.Contains("INSCOPE", StringComparison.Ordinal)
                    && !normalized.Contains("OUTOFSCOPE", StringComparison.Ordinal);

                if (normalized.Contains("OUTOFSCOPE", StringComparison.Ordinal))
                    inScope = false;
                else if (normalized.Contains("INSCOPE", StringComparison.Ordinal))
                    inScope = true;

                if (!inScope)
                    _logger.LogInformation("Blocked out-of-scope chat question.");

                return inScope;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Scope classification failed; blocking question (fail closed).");
                return false;
            }
        }

        private static bool LooksLikeProfileSkillQuery(string question)
        {
            var trimmed = question.Trim().TrimEnd('?').Trim();
            if (string.IsNullOrWhiteSpace(trimmed))
                return false;

            if (trimmed.Contains("zaid", StringComparison.OrdinalIgnoreCase))
                return true;

            if (ProfileLexicon.SkillTerms.Contains(trimmed) || ProfileLexicon.ProjectTerms.Contains(trimmed))
                return true;

            var lower = trimmed.ToLowerInvariant();

            foreach (var term in ProfileLexicon.ProjectTerms)
            {
                if (lower.Contains(term, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            foreach (var term in ProfileLexicon.SkillTerms)
            {
                if (!lower.Contains(term, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (trimmed.Length <= 64)
                    return true;

                if (ProfileLexicon.TopicSignals.Any(signal => lower.Contains(signal, StringComparison.Ordinal)))
                    return true;
            }

            return false;
        }

        private static bool LooksLikeHiringQuery(string question)
        {
            var lower = question.Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(lower))
                return false;

            return ProfileLexicon.HiringSignals.Any(signal => lower.Contains(signal, StringComparison.Ordinal));
        }

        internal static string NormalizeProfileQuestion(string question)
        {
            var trimmed = question.Trim();
            if (string.IsNullOrWhiteSpace(trimmed))
                return question;

            if (trimmed.Contains("zaid", StringComparison.OrdinalIgnoreCase))
                return trimmed;

            var core = trimmed.TrimEnd('?').Trim();
            var lower = core.ToLowerInvariant();

            if (LooksLikeHiringQuery(trimmed))
            {
                if (lower.Contains("rate", StringComparison.Ordinal)
                    || lower.Contains("fee", StringComparison.Ordinal)
                    || lower.Contains("price", StringComparison.Ordinal)
                    || lower.Contains("cost", StringComparison.Ordinal)
                    || lower.Contains("salary", StringComparison.Ordinal)
                    || lower.Contains("compensation", StringComparison.Ordinal))
                {
                    return "What is Zaid's hourly rate or pricing, and how should someone contact him about rates?";
                }

                if (lower.Contains("available", StringComparison.Ordinal)
                    || lower.Contains("availability", StringComparison.Ordinal)
                    || lower.Contains("hire", StringComparison.Ordinal))
                {
                    return "Is Zaid available for hire, and how should someone contact him?";
                }
            }

            if (ProfileLexicon.SkillTerms.Contains(core))
                return $"What is Zaid's experience and expertise with {ProfileLexicon.FormatSkillLabel(core)}?";

            // Keep dates and role qualifiers in questions such as "Current role at Turing?".
            if (ProfileLexicon.ProjectTerms.Contains(core))
                return $"What is Zaid's experience and work related to {core}?";

            if (ProfileLexicon.ProjectTerms.Any(term => lower.Contains(term, StringComparison.Ordinal)))
                return $"Regarding Zaid's work: {trimmed}";

            if (core.Length <= 64 && ProfileLexicon.SkillTerms.Any(term =>
                    lower.Contains(term, StringComparison.OrdinalIgnoreCase)))
            {
                return $"What is Zaid's experience and expertise related to: {trimmed}?";
            }

            return trimmed;
        }

        private async Task<PreparedChatTurn> PrepareChatTurnAsync(
            string question,
            List<(string Role, string Content)> history,
            CancellationToken cancellationToken)
        {
            var retrievalQuery = await BuildRetrievalQueryAsync(question, history, cancellationToken);
            var context = await BuildProfileContextAsync(retrievalQuery, cancellationToken);

            List<ChatMessage> messages =
            [
                ChatMessage.CreateSystemMessage(ChatPrompts.SystemPrompt),
                ChatMessage.CreateUserMessage(
                    $"Profile context for questions about Zaid:\n\n{context}")
            ];

            foreach (var (role, content) in history)
            {
                messages.Add(role == "user"
                    ? ChatMessage.CreateUserMessage(content)
                    : ChatMessage.CreateAssistantMessage(content));
            }

            messages.Add(ChatMessage.CreateUserMessage(question));

            return new PreparedChatTurn(messages);
        }

        private async Task<string> BuildProfileContextAsync(
            string retrievalQuery,
            CancellationToken cancellationToken)
        {
            if (GetPolicyChunkCount() == 0)
            {
                _logger.LogWarning("No embedded profile chunks found; using full profile text.");
                return await File.ReadAllTextAsync(_aboutPath, cancellationToken);
            }

            try
            {
                var queryEmbedding = await _embeddingClient!.GenerateEmbeddingAsync(
                    retrievalQuery,
                    cancellationToken: cancellationToken);
                var queryVector = queryEmbedding.Value.ToFloats().ToArray();

                var cosineChunks = GetTopChunksByCosine(queryVector, ChatSettings.RetrievalCandidateCount);
                var bm25Chunks = GetTopChunksByBm25(retrievalQuery, ChatSettings.RetrievalCandidateCount);
                var topChunks = FuseByReciprocalRank(cosineChunks, bm25Chunks, ChatSettings.RetrievalResultCount);

                if (topChunks.Count > 0)
                    return string.Join("\n\n", topChunks);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Hybrid retrieval failed; using full profile text.");
            }

            return await File.ReadAllTextAsync(_aboutPath, cancellationToken);
        }

        private bool ProfileIndexHasFts()
        {
            if (!File.Exists(_profileDbPath))
                return false;

            try
            {
                using var conn = new SqliteConnection($"Data Source={_profileDbPath}");
                conn.Open();

                var tableCheck = conn.CreateCommand();
                tableCheck.CommandText =
                    "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='PolicyChunksFts'";
                return Convert.ToInt32(tableCheck.ExecuteScalar()) > 0;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not verify FTS5 table.");
                return false;
            }
        }

        private int GetPolicyChunkCount()
        {
            if (!File.Exists(_profileDbPath))
                return 0;

            try
            {
                using var conn = new SqliteConnection($"Data Source={_profileDbPath}");
                conn.Open();

                var tableCheck = conn.CreateCommand();
                tableCheck.CommandText =
                    "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='PolicyChunks'";
                if (Convert.ToInt32(tableCheck.ExecuteScalar()) == 0)
                    return 0;

                var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT COUNT(*) FROM PolicyChunks";
                return Convert.ToInt32(cmd.ExecuteScalar());
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not read profile chunk count.");
                return 0;
            }
        }

        private sealed record PreparedChatTurn(List<ChatMessage> Messages);

        private string EnsureConversation(string? conversationId)
        {
            if (!string.IsNullOrWhiteSpace(conversationId)
                && Guid.TryParse(conversationId, out var parsed)
                && ConversationExists(parsed.ToString()))
            {
                return parsed.ToString();
            }

            var newId = Guid.NewGuid().ToString();
            using var conn = new SqliteConnection($"Data Source={_conversationsDbPath}");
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
            using var conn = new SqliteConnection($"Data Source={_conversationsDbPath}");
            conn.Open();

            var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM Conversations WHERE Id = $id";
            cmd.Parameters.AddWithValue("$id", conversationId);

            return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
        }

        private List<(string Role, string Content)> GetConversationHistory(string conversationId, int maxMessages)
        {
            using var conn = new SqliteConnection($"Data Source={_conversationsDbPath}");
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
            using var conn = new SqliteConnection($"Data Source={_conversationsDbPath}");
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
            List<(string Role, string Content)> history,
            CancellationToken cancellationToken)
        {
            if (history.Count == 0)
                return question;

            var historyText = string.Join(
                "\n",
                history.Select(message => $"{message.Role}: {message.Content}"));

            List<ChatMessage> rewriteMessages =
            [
                ChatMessage.CreateSystemMessage(ChatPrompts.RetrievalRewriteSystemPrompt),
                ChatMessage.CreateUserMessage(
                    $"Conversation history:\n{historyText}\n\nLatest question: {question}")
            ];

            using var helperCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            helperCts.CancelAfter(TimeSpan.FromSeconds(ChatLimits.HelperLlmTimeoutSeconds));

            var response = await _chatClient!.CompleteChatAsync(
                rewriteMessages,
                cancellationToken: helperCts.Token);
            var rewritten = response.Value.Content[0].Text.Trim();

            return string.IsNullOrWhiteSpace(rewritten) ? question : rewritten;
        }

        private List<string> GetTopChunksByCosine(float[] queryEmbedding, int topN)
        {
            using var conn = new SqliteConnection($"Data Source={_profileDbPath}");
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

        private List<string> GetTopChunksByBm25(string retrievalQuery, int topN)
        {
            var ftsQuery = BuildFtsQuery(retrievalQuery);
            if (string.IsNullOrWhiteSpace(ftsQuery))
                return [];

            try
            {
                using var conn = new SqliteConnection($"Data Source={_profileDbPath}");
                conn.Open();

                var tableCheck = conn.CreateCommand();
                tableCheck.CommandText =
                    "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='PolicyChunksFts'";
                if (Convert.ToInt32(tableCheck.ExecuteScalar()) == 0)
                    return [];

                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT c.Text
                    FROM PolicyChunksFts
                    JOIN PolicyChunks c ON c.Id = PolicyChunksFts.rowid
                    WHERE PolicyChunksFts MATCH $query
                    ORDER BY bm25(PolicyChunksFts)
                    LIMIT $limit";
                cmd.Parameters.AddWithValue("$query", ftsQuery);
                cmd.Parameters.AddWithValue("$limit", topN);

                var results = new List<string>();
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    results.Add(reader.GetString(0));

                return results;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "FTS5 BM25 retrieval failed for query: {Query}", ftsQuery);
                return [];
            }
        }

        internal static string BuildFtsQuery(string retrievalQuery)
        {
            var tokens = Regex.Split(retrievalQuery.ToLowerInvariant(), @"[^\p{L}\p{N}.#+]+")
                .Where(token => token.Length > 1 || token is "c" or "#")
                .Select(token => token.Trim('.'))
                .Where(token => token.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .Take(16)
                .Select(token => "\"" + token.Replace("\"", "", StringComparison.Ordinal) + "\"")
                .ToList();

            return tokens.Count == 0 ? string.Empty : string.Join(" OR ", tokens);
        }

        private static List<string> FuseByReciprocalRank(
            IReadOnlyList<string> cosineChunks,
            IReadOnlyList<string> bm25Chunks,
            int topN)
        {
            var scores = new Dictionary<string, double>(StringComparer.Ordinal);

            void AddRanks(IReadOnlyList<string> chunks)
            {
                for (var rank = 0; rank < chunks.Count; rank++)
                {
                    var text = chunks[rank];
                    var contribution = 1.0 / (ChatSettings.RrfK + rank + 1);
                    scores[text] = scores.TryGetValue(text, out var existing)
                        ? existing + contribution
                        : contribution;
                }
            }

            AddRanks(cosineChunks);
            AddRanks(bm25Chunks);

            return scores
                .OrderByDescending(pair => pair.Value)
                .Take(topN)
                .Select(pair => pair.Key)
                .ToList();
        }

        private static double CosineSimilarity(float[] v1, float[] v2)
        {
            double dot = 0.0, mag1 = 0.0, mag2 = 0.0;
            for (var i = 0; i < v1.Length; i++)
            {
                dot += v1[i] * v2[i];
                mag1 += v1[i] * v1[i];
                mag2 += v2[i] * v2[i];
            }

            var denom = Math.Sqrt(mag1) * Math.Sqrt(mag2);
            return denom <= 0 ? 0 : dot / denom;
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
