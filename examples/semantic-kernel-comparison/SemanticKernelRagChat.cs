using Microsoft.Extensions.AI;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.SemanticKernel.Connectors.OpenAI;

namespace SemanticKernelComparison;

/// <summary>
/// Semantic Kernel sketch equivalent of AboutService chat flow /
/// examples/python-comparison/langchain_rag_chat.py.
///
/// C# mapping:
/// - EmbeddingClient.GenerateEmbeddingAsync -> IEmbeddingGenerator
/// - GetTopChunks                         -> SharedStore.GetTopChunks
/// - GetConversationHistory               -> SharedStore.LoadHistory
/// - ChatClient.CompleteChatAsync         -> IChatCompletionService + ChatHistory
/// - SaveMessage                          -> SharedStore.SaveMessage
/// </summary>
internal static class SemanticKernelRagChat
{
    private const string SystemPrompt =
        "You are a helpful assistant that answers questions about Zaid Sanaullah. " +
        "Use the provided profile context and the conversation history. " +
        "If the answer is not in the context, say you do not have that information.";

    public static async Task<ChatAnswer> GetChatAnswerAsync(
        string question,
        string? conversationId = null,
        CancellationToken cancellationToken = default)
    {
        var apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY")
            ?? throw new InvalidOperationException("Set OPENAI_API_KEY before running this example.");

        var builder = Kernel.CreateBuilder();
        builder.AddOpenAIChatCompletion("gpt-4o-mini", apiKey);
        builder.AddOpenAIEmbeddingGenerator("text-embedding-3-small", apiKey);
        var kernel = builder.Build();

        var chat = kernel.GetRequiredService<IChatCompletionService>();
        var embeddings = kernel.GetRequiredService<IEmbeddingGenerator<string, Embedding<float>>>();

        using var conn = SharedStore.Connect(ResolveDbPath());
        SharedStore.EnsureSchema(conn);

        conversationId = SharedStore.EnsureConversation(conn, conversationId);

        var embedding = await embeddings.GenerateAsync(question, cancellationToken: cancellationToken);
        var queryVector = embedding.Vector.ToArray();
        var context = string.Join("\n\n", SharedStore.GetTopChunks(conn, queryVector, topN: 3));
        var history = SharedStore.LoadHistory(conn, conversationId);

        var chatHistory = new ChatHistory(SystemPrompt);
        chatHistory.AddUserMessage($"Use the following profile context when answering:\n\n{context}");

        foreach (var (role, content) in history)
        {
            if (role == "user")
                chatHistory.AddUserMessage(content);
            else
                chatHistory.AddAssistantMessage(content);
        }

        chatHistory.AddUserMessage(question);

        var response = await chat.GetChatMessageContentAsync(
            chatHistory,
            executionSettings: new OpenAIPromptExecutionSettings { Temperature = 0 },
            kernel: kernel,
            cancellationToken: cancellationToken);

        var answer = (response.Content ?? string.Empty).Trim();

        SharedStore.SaveMessage(conn, conversationId, "user", question);
        SharedStore.SaveMessage(conn, conversationId, "assistant", answer);

        return new ChatAnswer(conversationId, answer);
    }

    private static string ResolveDbPath()
    {
        // bin/Debug/net10.0 -> repo root Data/embeddings.db (same convention as Python sketches)
        var fromOutput = Path.GetFullPath(
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Data", "embeddings.db"));
        if (File.Exists(fromOutput))
            return fromOutput;

        var fromCwd = Path.GetFullPath(
            Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "Data", "embeddings.db"));
        if (File.Exists(fromCwd))
            return fromCwd;

        return fromOutput;
    }
}

internal sealed record ChatAnswer(string ConversationId, string Answer);
