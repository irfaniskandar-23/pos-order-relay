using System.Text;
using Microsoft.AspNetCore.Http;
using OrderPlane.Functions.Extensions;
using Xunit;

namespace OrderPlane.UnitTests.Requests;

/// <summary>
/// The webhook keeps the body exactly as sent, and refuses bytes that can't be JSON (ADR-0003 §2).
/// </summary>
public sealed class ReadRawBodyTests
{
    [Fact]
    public async Task The_body_is_read_unchanged()
    {
        string sent = "{ \"note\" : \"少糖, less sugar\" }";
        HttpRequest request = RequestWithBytes(Encoding.UTF8.GetBytes(sent));

        string read = await request.ReadRawBodyAsync(TestContext.Current.CancellationToken);

        Assert.Equal(sent, read);
    }

    [Fact]
    public async Task Bytes_that_arent_utf8_throw()
    {
        byte[] bytes = [(byte)'{', (byte)'"', 0xFF, (byte)'"', (byte)'}'];
        HttpRequest request = RequestWithBytes(bytes);

        await Assert.ThrowsAsync<InvalidJsonBodyException>(() => request.ReadRawBodyAsync(TestContext.Current.CancellationToken));
    }

    private static HttpRequest RequestWithBytes(byte[] bytes)
    {
        DefaultHttpContext context = new();
        context.Request.Body = new MemoryStream(bytes);
        return context.Request;
    }
}
