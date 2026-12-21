using OpsPortal.Api.Models;

namespace OpsPortal.Api.Services;

public interface IAssistantService
{
    AssistantStatusDto GetStatus();

    AssistantSources.Source? GetSource(string kind, string id);

    Task<IReadOnlyList<AssistantConversationDto>> ListConversationsAsync(CancellationToken cancellationToken);

    Task<AssistantTranscriptDto?> GetConversationAsync(Guid id, CancellationToken cancellationToken);

    Task<AssistantAnswerDto> AskAsync(AssistantQuestionDto request, CancellationToken cancellationToken);
}
