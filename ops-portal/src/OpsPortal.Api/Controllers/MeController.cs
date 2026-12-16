using Microsoft.AspNetCore.Mvc;
using OpsPortal.Api.Middleware;
using OpsPortal.Api.Models;

namespace OpsPortal.Api.Controllers;

/// <summary>The signed-in person. No service: there's nothing to look up.</summary>
[ApiController]
[Route("api/me")]
public sealed class MeController(SignedInUser signedInUser) : ControllerBase
{
    [HttpGet]
    public ActionResult<MeDto> Get()
    {
        PortalUser user = signedInUser.User;
        return new MeDto(user.UserId, user.Role, user.Name);
    }
}
