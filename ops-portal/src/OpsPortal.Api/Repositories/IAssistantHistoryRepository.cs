namespace OpsPortal.Api.Repositories;

public interface IAssistantHistoryRepository
{
    Task<IReadOnlyList<AssistantConversation>> ListAsync(string owner, CancellationToken cancellationToken);

    Task<AssistantConversation?> FindAsync(string owner, Guid conversationId, CancellationToken cancellationToken);

    Task<AssistantTurn?> FindTurnAsync(string owner, Guid turnId, CancellationToken cancellationToken);

    Task<IReadOnlyList<AssistantTurn>> ReadTurnsAsync(string owner, Guid conversationId, int? last, CancellationToken cancellationToken);

    Task<bool> TrySaveAsync(AssistantConversation conversation, AssistantTurn turn, bool newChat, CancellationToken cancellationToken);
}
