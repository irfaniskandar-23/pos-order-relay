using System.ComponentModel.DataAnnotations;

namespace OpsPortal.Api.Models;

public sealed record AssistantQuestionDto(
    [Required, StringLength(2000)]
    string Question,

    [StringLength(128)]
    string? Order,

    Guid? ConversationId,

    Guid? TurnId
);
