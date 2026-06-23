using System.ComponentModel.DataAnnotations;

namespace GetToKnowZaid.Models;

public record ChatRequest(
    [property: Required]
    [property: StringLength(2000)]
    string Question,
    string? ConversationId);

public record ChatResponse(string ConversationId, string Answer);
