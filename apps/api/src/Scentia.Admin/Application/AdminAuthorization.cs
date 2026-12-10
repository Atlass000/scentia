using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Scentia.Contracts;

namespace Scentia.Admin.Application;

public sealed class AdminRequirement : IAuthorizationRequirement;

/// <summary>Signed in is not enough: the user must hold the Admin role in the database right now, not only in an old cookie.</summary>
public sealed class AdminHandler(IUserAdmin users) : AuthorizationHandler<AdminRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, AdminRequirement requirement)
    {
        if (Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) && await users.IsAdminAsync(id, CancellationToken.None))
        {
            context.Succeed(requirement);
        }
    }
}
