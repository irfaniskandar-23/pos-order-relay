namespace OpsPortal.Api.Models;

public sealed record AssistantAnswerDto(
    string Text,

    IReadOnlyList<AssistantSourceDto> Sources,

    AssistantStatusDto Status,

    string? UsageNote,

    Guid ConversationId,

    Guid TurnId
);

public sealed record AssistantSourceDto(
    string Title,

    string Url
);

public sealed record AssistantStatusDto(
    bool Available,

    int Remaining,

    int Limit
);
