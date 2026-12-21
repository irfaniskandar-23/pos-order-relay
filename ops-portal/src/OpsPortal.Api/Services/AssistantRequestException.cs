namespace OpsPortal.Api.Services;

public sealed class AssistantRequestException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
