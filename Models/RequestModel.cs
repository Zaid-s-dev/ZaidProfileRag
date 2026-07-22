using System.ComponentModel.DataAnnotations;
using GetToKnowZaid.Constants;

namespace GetToKnowZaid.Models;

public record ChatRequest(
    [Required]
    [StringLength(ChatLimits.MaxQuestionLength)]
    string Question,
    string? ConversationId);

public record ChatResponse(string ConversationId, string Answer);

public record TranscribeResponse(string Text);

public readonly record struct ChatStreamUpdate(string? ConversationId, string? Delta);
