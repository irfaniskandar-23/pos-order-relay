namespace OpsPortal.Api.Models;

public sealed record AssistantConversationDto(
    Guid Id,

    string Title,

    DateTimeOffset UpdatedAt
);

public sealed record AssistantTranscriptDto(
    AssistantConversationDto Conversation,

    IReadOnlyList<AssistantTurnDto> Turns
);

public sealed record AssistantTurnDto(
    Guid Id,

    string Question,

    string Text,

    IReadOnlyList<AssistantSourceDto> Sources,

    string? UsageNote
);
