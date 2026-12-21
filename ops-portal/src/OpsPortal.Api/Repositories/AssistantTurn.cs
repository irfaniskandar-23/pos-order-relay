namespace OpsPortal.Api.Repositories;

public sealed class AssistantTurn
{
    public Guid Id { get; init; }

    public Guid ConversationId { get; init; }

    public int Number { get; init; }

    public string Question { get; init; } = "";

    public string Answer { get; init; } = "";

    public string SourcesJson { get; init; } = "[]";

    public string? UsageNote { get; init; }

    public DateTimeOffset CreatedAt { get; init; }
}
