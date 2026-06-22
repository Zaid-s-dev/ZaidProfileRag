namespace GetToKnowZaid.Models;

public record ChatRequest(string Question, string? ConversationId);

public record ChatResponse(string ConversationId, string Answer);
