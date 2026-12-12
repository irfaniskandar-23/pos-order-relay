using Microsoft.AspNetCore.Mvc;

namespace OpsPortal.ApiTests;

/// <summary>Fails on purpose, to show what the browser gets when code throws.</summary>
[ApiController]
[Route("api/test")]
public sealed class ThrowingController : ControllerBase
{
    public const string SecretDetail = "secret detail";

    [HttpGet("throw")]
    public IActionResult Throw()
    {
        throw new InvalidOperationException(SecretDetail);
    }
}
