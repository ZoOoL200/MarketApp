using System.Diagnostics;
using MarketApp.Application.Common.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace MarketApp.Api.ExceptionHandling;

public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(
        ILogger<GlobalExceptionHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var traceId = Activity.Current?.Id
            ?? httpContext.TraceIdentifier;

        var isConflict = exception is ConflictException or PriceFloorException;
        if(exception is PriceFloorException floor)
        {
            var db=httpContext.RequestServices.GetRequiredService<MarketApp.Infrastructure.Persistence.AppDbContext>();
            // Failed business transaction has been disposed; never save pending business changes.
            db.ChangeTracker.Clear();
            var audit=db.CreateAuditEvent("PriceProtection","RejectedBelowFloor");
            audit.BranchId=floor.BranchId;audit.EntityId=floor.ProductId.ToString();audit.Severity="Warning";
            audit.ChangesJson="{\"RejectedBelowFloor\":true}";
            db.AuditEvents.Add(audit);db.NotificationOutbox.Add(new(){AuditEventId=audit.Id});
            await db.SaveChangesAsync(cancellationToken);
        }

        var statusCode = exception is RequestException request ? request.StatusCode : isConflict
            ? StatusCodes.Status409Conflict
            : StatusCodes.Status500InternalServerError;

        if (isConflict)
        {
            _logger.LogWarning(
                "Data conflict. TraceId: {TraceId}. Message: {Message}",
                traceId,
                exception.Message);
        }
        else
        {
            _logger.LogError(
                exception,
                "Unhandled exception. TraceId: {TraceId}",
                traceId);
        }

        var problem = new ProblemDetails
        {
            Status = statusCode,

            Title = exception is RequestException ? "Request could not be completed." : isConflict
                ? "Data conflict."
                : "An unexpected error occurred.",

            Detail = exception is RequestException ? exception.Message : isConflict
                ? exception.Message
                : "The request could not be completed. " +
                  "Contact support if the problem continues.",

            Instance = httpContext.Request.Path.Value
        };

        problem.Extensions["traceId"] = traceId;

        httpContext.Response.StatusCode = statusCode;

        await httpContext.Response.WriteAsJsonAsync(
            problem,
            options: null,
            contentType: "application/problem+json",
            cancellationToken: cancellationToken);

        return true;
    }
}