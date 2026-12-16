using System.Net;
using System.Text.Json.Nodes;
using Xunit;

namespace OpsPortal.ApiTests;

/// <summary>The reason filter's choices, from the error catalog (API contract, <c>GET /api/reasons</c>).</summary>
public sealed class ReasonsTests(PortalFactory portal) : IClassFixture<PortalFactory>
{
    private const string ReasonsPath = "/api/reasons";

    [Fact]
    public async Task A_signed_in_person_gets_every_reason_with_its_title_in_title_order()
    {
        HttpClient client = portal.CreateClient();
        string header = Identity.Header(Identity.OtherDirectoryId, Identity.OtherObjectId);
        client.DefaultRequestHeaders.Add(Identity.HeaderName, header);

        string body = await client.GetStringAsync(ReasonsPath, Ct);
        var json = JsonNode.Parse(body);

        Assert.NotNull(json);
        JsonArray? reasons = json["reasons"]?.AsArray();
        Assert.NotNull(reasons);
        Assert.Equal(11, reasons.Count);
        JsonNode? posError = reasons.FirstOrDefault(IsPosError);
        Assert.NotNull(posError);
        Assert.Equal("The POS returned an error", posError["title"]?.GetValue<string>());
        IEnumerable<string> titles = reasons.Select(TitleOf);
        IEnumerable<string> sorted = titles.Order(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(sorted, titles);
    }

    [Fact]
    public async Task No_identity_gets_401()
    {
        HttpClient client = portal.CreateClient();

        HttpResponseMessage response = await client.GetAsync(ReasonsPath, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static bool IsPosError(JsonNode? reason)
    {
        string? code = reason?["code"]?.GetValue<string>();
        return code == "POS_ERROR";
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
