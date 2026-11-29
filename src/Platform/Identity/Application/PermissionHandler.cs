using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Authorization;

namespace LegalDesk.Platform.Identity.Application;

/// <summary>Checks <see cref="PermissionRequirement"/> against the User's Active Profile (ADR-0036 §4).</summary>
internal sealed class PermissionHandler(IAccess access) : AuthorizationHandler<PermissionRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var snapshot = await access.OfAsync(context.User, CancellationToken.None);
        if (requirement.AnyOf.Any(snapshot.Has))
        {
            context.Succeed(requirement);
        }
    }
}
