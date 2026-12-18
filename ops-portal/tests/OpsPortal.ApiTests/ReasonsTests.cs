using System.Net;
using System.Text.Json.Nodes;
using Xunit;

namespace OpsPortal.ApiTests;

/// <summary>The reason filter's choices, from the error catalog (API contract, <c>GET /api/reasons</c>).</summary>
public sealed class ReasonsTests(PortalFactory portal) : IClassFixture<PortalFactory>
{
    private const string ReasonsPath = "/api/reasons";

    [Fact]
    public async Task A_signed_in_person_gets_each_reason_that_explains_a_status_in_title_order()
    {
        JsonArray reasons = await ReadReasonsAsync();

        Assert.Equal(10, reasons.Count);
        Assert.DoesNotContain(reasons, IsAlreadyInPos);
        JsonNode? posError = reasons.FirstOrDefault(IsPosError);
        Assert.NotNull(posError);
        Assert.Equal("The POS returned an error", posError["title"]?.GetValue<string>());
        IEnumerable<string> titles = reasons.Select(TitleOf);
        IEnumerable<string> sorted = titles.Order(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(sorted, titles);
    }

    /// <summary>The values come in the Status filter's own order (screens spec, Filters).</summary>
    [Theory]
    [InlineData("POS_ERROR", new[] { "retrying", "needsAttention", "FAILED", "stuck" })]
    [InlineData("RATE_LIMITED", new[] { "retrying", "needsAttention", "stuck" })]
    [InlineData("POS_REJECTED", new[] { "needsAttention", "REJECTED" })]
    [InlineData("POS_KEY_MISSING", new[] { "needsAttention", "REQUIRE_SETUP" })]
    public async Task Each_reason_lists_the_status_filter_values_it_can_appear_under(string code, string[] statuses)
    {
        JsonArray reasons = await ReadReasonsAsync();

        JsonNode? reason = reasons.FirstOrDefault(node => CodeOf(node) == code);
        Assert.NotNull(reason);
        JsonArray? listed = reason["statuses"]?.AsArray();
        Assert.NotNull(listed);
        IEnumerable<string> values = listed.Select(ValueOf);
        Assert.Equal(statuses, values);
    }

    [Fact]
    public async Task No_identity_gets_401()
    {
        HttpClient client = portal.CreateClient();

        HttpResponseMessage response = await client.GetAsync(ReasonsPath, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<JsonArray> ReadReasonsAsync()
    {
        HttpClient client = portal.CreateClient();
        string header = Identity.Header(Identity.OtherDirectoryId, Identity.OtherObjectId);
        client.DefaultRequestHeaders.Add(Identity.HeaderName, header);

        string body = await client.GetStringAsync(ReasonsPath, Ct);
        var json = JsonNode.Parse(body);
        Assert.NotNull(json);
        JsonArray? reasons = json["reasons"]?.AsArray();
        Assert.NotNull(reasons);
        return reasons;
    }

    private static bool IsPosError(JsonNode? reason)
    {
        return CodeOf(reason) == "POS_ERROR";
    }

    private static bool IsAlreadyInPos(JsonNode? reason)
    {
        return CodeOf(reason) == "ALREADY_IN_POS";
    }

    private static string? CodeOf(JsonNode? reason)
    {
        return reason?["code"]?.GetValue<string>();
    }

    private static string ValueOf(JsonNode? value)
    {
        string? text = value?.GetValue<string>();
        if (text is null)
        {
            return string.Empty;
        }

        return text;
    }

    private static string TitleOf(JsonNode? reason)
    {
        string? title = reason?["title"]?.GetValue<string>();
        if (title is null)
        {
            return string.Empty;
        }

        return title;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
