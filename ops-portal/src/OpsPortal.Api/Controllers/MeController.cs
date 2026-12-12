using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using OpsPortal.Api.Middleware;
using OpsPortal.Api.Models;

namespace OpsPortal.Api.Controllers;

/// <summary>The signed-in person. No service: there's nothing to look up.</summary>
[ApiController]
[Route("api/me")]
public sealed class MeController : ControllerBase
{
    [HttpGet]
    public ActionResult<MeDto> Get()
    {
        string? userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null)
        {
            return Unauthorized();
        }

        string role = PortalRoles.Reviewer;
        if (User.IsInRole(PortalRoles.Admin))
        {
            role = PortalRoles.Admin;
        }

        return new MeDto(userId, role);
    }
}
