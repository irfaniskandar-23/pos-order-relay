using Microsoft.AspNetCore.Mvc;
using OpsPortal.Api.Models;
using OpsPortal.Api.Services;

namespace OpsPortal.Api.Controllers;

[ApiController]
[Route("api/assistant")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AssistantController(IAssistantService assistant) : ControllerBase
{
    [HttpGet("status")]
    public ActionResult<AssistantStatusDto> GetStatus()
    {
        return assistant.GetStatus();
    }

    [HttpGet("conversations")]
    [ProducesResponseType<IReadOnlyList<AssistantConversationDto>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<AssistantConversationDto>> ListConversations(CancellationToken cancellationToken)
    {
        return assistant.ListConversationsAsync(cancellationToken);
    }

    [HttpGet("conversations/{id:guid}")]
    [ProducesResponseType<AssistantTranscriptDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<AssistantTranscriptDto>> GetConversation(Guid id, CancellationToken cancellationToken)
    {
        AssistantTranscriptDto? transcript = await assistant.GetConversationAsync(id, cancellationToken);
        if (transcript is null)
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Chat not found.");
        }

        return transcript;
    }

    [HttpPost]
    [RequestSizeLimit(16 * 1024)]
    [ProducesResponseType<AssistantAnswerDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<ActionResult<AssistantAnswerDto>> Ask(AssistantQuestionDto request, CancellationToken cancellationToken)
    {
        try
        {
            return await assistant.AskAsync(request, cancellationToken);
        }
        catch (AssistantRequestException exception)
        {
            return Problem(statusCode: exception.StatusCode, title: exception.Message);
        }
    }

    [HttpGet("sources/{kind}/{id}")]
    [Produces("text/plain")]
    public IActionResult GetSource(string kind, string id)
    {
        AssistantSources.Source? source = assistant.GetSource(kind, id);
        if (source is null)
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Assistant source not found");
        }

        return Content($"{source.Link.Title}\n\n{source.Text}", "text/plain; charset=utf-8");
    }
}
