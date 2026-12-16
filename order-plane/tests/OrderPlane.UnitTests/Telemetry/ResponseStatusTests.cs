using Microsoft.AspNetCore.Mvc;
using OrderPlane.Functions.Middleware;
using Xunit;

namespace OrderPlane.UnitTests.Telemetry;

/// <summary>The status code a function's result will answer with, so its span can carry it.</summary>
public sealed class ResponseStatusTests
{
    [Fact]
    public void An_ok_result_answers_200()
    {
        int? status = ResponseStatusMiddleware.StatusOf(new OkResult());

        Assert.Equal(200, status);
    }

    [Fact]
    public void A_bad_request_answers_400()
    {
        int? status = ResponseStatusMiddleware.StatusOf(new BadRequestObjectResult("bad"));

        Assert.Equal(400, status);
    }

    [Fact]
    public void An_object_result_without_a_status_answers_200()
    {
        int? status = ResponseStatusMiddleware.StatusOf(new ObjectResult("body"));

        Assert.Equal(200, status);
    }

    [Fact]
    public void A_result_that_is_not_an_action_result_has_no_status()
    {
        int? status = ResponseStatusMiddleware.StatusOf("text");

        Assert.Null(status);
    }
}
