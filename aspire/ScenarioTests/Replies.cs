using Xunit;

/// <summary>
/// Every reply with a body is JSON (ADR-0022 §7). Errors use the problem details type, which is JSON too.
/// <see href="https://www.rfc-editor.org/rfc/rfc9457"/>
/// </summary>
internal static class Replies
{
    private const string Json = "application/json";
    private const string ProblemJson = "application/problem+json";

    public static void AssertJson(HttpResponseMessage response)
    {
        string? mediaType = response.Content.Headers.ContentType?.MediaType;
        string[] jsonTypes = [Json, ProblemJson];

        Assert.Contains(mediaType, jsonTypes);
    }
}
