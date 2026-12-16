using MarketApp.Api.Configuration;
using MarketApp.Api.Documentation;
using MarketApp.Api.ExceptionHandling;
using MarketApp.Api.Middleware;
using MarketApp.Application.Common.Security;
using MarketApp.Application.Extensions;
using MarketApp.Infrastructure.Extension;
using MarketApp.Infrastructure.Identity;
using MarketApp.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.ApplicationServices();
builder.Services.AddMarketInfrastructure(builder.Configuration);
builder.Services.AddControllers();
builder.Services.AddMarketOpenApi();
builder.Services.AddMarketOperations(
    builder.Configuration,
    builder.Environment);

builder.Services.AddProblemDetails();

builder.Services.AddExceptionHandler<DatabaseConflictHandler>();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.AddAuthorization(options =>
{
    var stakeholderPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .RequireRole(AppRoles.Stakeholder)
        .Build();

    options.DefaultPolicy = stakeholderPolicy;
    options.FallbackPolicy = stakeholderPolicy;

    options.AddPolicy("AuthenticatedUser", policy =>
    {
        policy.RequireAuthenticatedUser();
    });
});

var app = builder.Build();

// Run one explicitly requested initialization operation, then exit.
var initializeRoles =
    app.Configuration.GetValue<bool>("InitializeRoles");

var initializeSystemAdmin =
    app.Configuration.GetValue<bool>("InitializeSystemAdmin");

var initializeIdentity =
    app.Configuration.GetValue<bool>("InitializeIdentity");

var initializationCount =
    (initializeRoles ? 1 : 0)
    + (initializeSystemAdmin ? 1 : 0)
    + (initializeIdentity ? 1 : 0);

if (initializationCount > 1)
{
    throw new InvalidOperationException(
        "Choose only one initialization option: InitializeRoles, "
        + "InitializeSystemAdmin, or InitializeIdentity.");
}

if (initializationCount == 1)
{
    if (!app.Environment.IsDevelopment())
    {
        throw new InvalidOperationException(
            "Initialization commands are restricted to Development.");
    }

    await using var scope = app.Services.CreateAsyncScope();

    var initializer =
        scope.ServiceProvider.GetRequiredService<IdentityInitializer>();

    string message;

    if (initializeRoles)
    {
        message = await initializer.InitializeRolesAsync();
    }
    else if (initializeSystemAdmin)
    {
        message = await initializer.InitializeSystemAdminAsync();
    }
    else
    {
        message = await initializer.InitializeAsync();
    }

    Console.WriteLine(message);

    return;
}

// Ahmed 2026-12-17: a fresh database gets its first SystemAdmin automatically. Opt-in with
// BootstrapSystemAdmin:AutoCreate=true plus UserName and Password (secrets in the host's dashboard, never in Git).
// It does nothing when a SystemAdmin already exists, and a failure here never stops the API from starting.
if (app.Configuration.GetValue<bool>("BootstrapSystemAdmin:AutoCreate"))
{
    try
    {
        await using var bootstrapScope = app.Services.CreateAsyncScope();
        var message = await bootstrapScope.ServiceProvider
            .GetRequiredService<IdentityInitializer>().InitializeSystemAdminAsync();
        app.Logger.LogInformation("First SystemAdmin check: {Message}", message);
    }
    catch (Exception exception)
    {
        app.Logger.LogError("First SystemAdmin was not created: {Reason}", exception.Message);
    }
}

// Configure the HTTP request pipeline.
app.UseForwardedHeaders();

app.UseExceptionHandler();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseRouting();

app.UseCors("ManagerWeb");

app.UseRateLimiter();

app.UseMiddleware<SecurityAuditMiddleware>();

app.UseAuthentication();

app.UseMiddleware<IdentitySessionMiddleware>();

app.UseMiddleware<OwnerObserverMiddleware>();
app.UseAuthorization();

app.MapControllers();

app.MapOpenApi().RequireAuthorization();

app.MapMarketHealth();

if (app.Environment.IsDevelopment())
{
    app.MapGet("/health/database", async (AppDbContext db) =>
    {
        var connected = await db.Database.CanConnectAsync();

        return connected
            ? Results.Ok(new { database = "Connected" })
            : Results.Problem(
                detail: "Could not connect to PostgreSQL.",
                statusCode: 503);
    });

    app.MapGet("/debug/errors/conflict", ThrowTestConflict);

    app.MapGet("/debug/errors/unexpected", ThrowTestUnexpected);
}

app.Run();

static IResult ThrowTestConflict()
{
    throw new MarketApp.Application.Common.Exceptions
        .ConflictException("This is a test conflict.");
}

static IResult ThrowTestUnexpected()
{
    throw new InvalidOperationException(
        "Technical test details that should appear only in logs.");
}