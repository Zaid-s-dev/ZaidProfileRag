namespace ZaidProfileRag.Constants;

public static class ChatSettings
{
    public const int MaxHistoryMessages = 20;
    public const int RetrievalCandidateCount = 8;
    public const int RetrievalResultCount = 6;
    public const int RrfK = 60;

    public const string ChatModel = "gpt-4o-mini";
    public const string EmbeddingModel = "text-embedding-3-small";
    public const string TranscriptionModel = "gpt-4o-mini-transcribe";
}
