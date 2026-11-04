using Microsoft.OpenApi;
using Microsoft.AspNetCore.Authorization;
using System.Text.Json;
namespace MarketApp.Api.Documentation;

public static class OpenApiRegistration
{
    public static IServiceCollection AddMarketOpenApi(this IServiceCollection services)
    {
        return services.AddOpenApi(options => options.AddOperationTransformer((operation, context, ct) =>
        {
            var metadata = context.Description.ActionDescriptor.EndpointMetadata;
            var anonymous = metadata.OfType<IAllowAnonymous>().Any();
            var authorization = metadata.OfType<IAuthorizeData>().ToArray();
            var groups = anonymous ? Array.Empty<string[]>() : authorization
                .Where(x => !string.IsNullOrWhiteSpace(x.Roles))
                .Select(x => x.Roles!.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)).ToArray();
            // The configured default/fallback requires Stakeholder when no explicit policy is present.
            if (!anonymous && (authorization.Length == 0 || authorization.Any(x => string.IsNullOrEmpty(x.Roles) && string.IsNullOrEmpty(x.Policy))))
                groups = groups.Append(new[] { "Stakeholder" }).ToArray();
            operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
            operation.Extensions["x-required-role-groups"] = new JsonNodeExtension(JsonSerializer.SerializeToNode(groups)!);
            return Task.CompletedTask;
        }).AddDocumentTransformer((document, context, ct) =>
        {
            document.Info.Title = "MarketApp API";
            document.Info.Version = "v1";
            document.Info.Description = "Multi-branch inventory, pricing, sales and management API. Use a bearer access token. Branch assignments and role checks also apply.";
            document.Servers = [new OpenApiServer { Url = "/" }];
            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
            { Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT" };
            document.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", document)] = [] }];
            string[] anonymous = ["/api/auth/login", "/api/auth/refresh", "/api/auth/forgot-password",
                "/api/auth/reset-password", "/api/auth/confirm-email", "/health/live"];
            foreach (var path in document.Paths)
                if (anonymous.Contains(path.Key) && path.Value.Operations is not null)
                    foreach (var operation in path.Value.Operations.Values) operation.Security = [];
            return Task.CompletedTask;
        }));
    }
}
