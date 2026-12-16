using MarketApp.Api.Controllers;
using MarketApp.Application.Common.Security;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Authorization;

namespace MarketApp.Api.Middleware;

public sealed class OwnerObserverMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.User.IsInRole(AppRoles.Stakeholder))
        {
            context.User = OwnerAccess.Effective(context.User);
            var controller = context.GetEndpoint()?.Metadata
                .GetMetadata<ControllerActionDescriptor>()?.ControllerTypeInfo.AsType();
            var method = context.Request.Method;
            var readRequest = HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);
            var personalRequest = controller == typeof(AuthController) || controller == typeof(NotificationsController)
                // The owner hands out password reset codes to staff (Ahmed 2026-12-14); the service limits the targets.
                || controller == typeof(PasswordResetCodesController)
                // Read-only dry run of the opening workbook; it never writes.
                || controller == typeof(OpeningImportController);
            if (!personalRequest && context.Request.Path.StartsWithSegments("/api"))
            {
                // SystemAdmin is granted to the owner separately (Ahmed 2026-12-08) and lets the owner manage users.
                var roles = OwnerAccess.OperationalRoles.Append(AppRoles.SystemAdmin).Where(context.User.IsInRole).ToArray();
                var grants = context.GetEndpoint()?.Metadata.GetOrderedMetadata<IAuthorizeData>()
                    .Where(a => !string.IsNullOrWhiteSpace(a.Roles))
                    .Select(a => a.Roles!.Split(',', StringSplitOptions.TrimEntries)).ToList();
                bool operational = roles.Length > 0 && grants is { Count: > 0 } &&
                    grants.All(group => group.Intersect(roles, StringComparer.Ordinal).Any());
                if (operational)
                {
                    // Never use the owner's unrestricted view to authorize an operational action.
                    // For inventory directories keep the overview; writes check scope independently.
                    if (!readRequest || (controller != typeof(BranchesController) &&
                        controller != typeof(InventoryLocationsController) && controller != typeof(StockController)))
                        context.User = OwnerAccess.WithoutObserver(context.User);
                }
                else if (!readRequest)
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return;
                }
            }
        }
        await next(context);
    }
}
