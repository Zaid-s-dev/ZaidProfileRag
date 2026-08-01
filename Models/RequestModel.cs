using System.ComponentModel.DataAnnotations;
using ZaidProfileRag.Constants;

namespace ZaidProfileRag.Models;

public record ChatRequest(
    [Required]
    [StringLength(ChatLimits.MaxQuestionLength)]
    string Question,
    [StringLength(ChatLimits.MaxConversationIdLength)]
    string? ConversationId);

public record ChatResponse(string ConversationId, string Answer);

public record TranscribeResponse(string Text);

public readonly record struct ChatStreamUpdate(string? ConversationId, string? Delta);
