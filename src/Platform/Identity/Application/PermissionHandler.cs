using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Platform.Identity.Application;

/// <summary>
/// Checks <see cref="PermissionRequirement"/> against the User's Active Profile (ADR-0036 §4). <see cref="IAccess"/> is
/// resolved only when a requirement is checked: ASP.NET Core builds every handler for every authorization, also for
/// anonymous requests, which have no Tenant and so no database to read.
/// </summary>
internal sealed class PermissionHandler(IServiceProvider services) : AuthorizationHandler<PermissionRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var snapshot = await services.GetRequiredService<IAccess>().OfAsync(context.User, CancellationToken.None);
        if (requirement.AnyOf.Any(snapshot.Has))
        {
            context.Succeed(requirement);
        }
    }
}
