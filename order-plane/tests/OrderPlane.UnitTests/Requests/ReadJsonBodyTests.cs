using System.Text;
using Microsoft.AspNetCore.Http;
using OrderPlane.Functions.Extensions;
using OrderPlane.Functions.Models.Tokens;
using Xunit;

namespace OrderPlane.UnitTests.Requests;

/// <summary>
/// A caller's bad body becomes one exception, which the exception handler turns into a 400 (ADR-0026).
/// </summary>
public sealed class ReadJsonBodyTests
{
    [Fact]
    public async Task A_good_body_is_read()
    {
        HttpRequest request = RequestWithBody("""{"grant_type":"client_credentials","client_id":"abc","client_secret":"xyz"}""");

        TokenRequestDto body = await request.ReadJsonBodyAsync<TokenRequestDto>(TestContext.Current.CancellationToken);

        Assert.Equal("client_credentials", body.GrantType);
        Assert.Equal("abc", body.ClientId);
    }

    [Fact]
    public async Task Text_that_isnt_json_throws()
    {
        HttpRequest request = RequestWithBody("{not json");

        await Assert.ThrowsAsync<InvalidJsonBodyException>(() => request.ReadJsonBodyAsync<TokenRequestDto>(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_literal_null_throws()
    {
        HttpRequest request = RequestWithBody("null");

        await Assert.ThrowsAsync<InvalidJsonBodyException>(() => request.ReadJsonBodyAsync<TokenRequestDto>(TestContext.Current.CancellationToken));
    }

    private static HttpRequest RequestWithBody(string body)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(body);

        DefaultHttpContext context = new();
        context.Request.Body = new MemoryStream(bytes);
        return context.Request;
    }
}
