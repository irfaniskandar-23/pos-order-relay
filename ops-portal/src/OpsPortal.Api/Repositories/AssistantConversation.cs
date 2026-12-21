namespace OpsPortal.Api.Repositories;

public sealed class AssistantConversation
{
    public Guid Id { get; init; }

    public string OwnerUserId { get; init; } = "";

    public string Title { get; init; } = "";

    public DateTimeOffset UpdatedAt { get; set; }
}
