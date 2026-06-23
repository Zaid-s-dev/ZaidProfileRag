using System.ComponentModel.DataAnnotations;

namespace GetToKnowZaid.Models;

public record ChatRequest(
    [Required]
    [StringLength(2000)]
    string Question,
    string? ConversationId);

public record ChatResponse(string ConversationId, string Answer);

public readonly record struct ChatStreamUpdate(string? ConversationId, string? Delta);
