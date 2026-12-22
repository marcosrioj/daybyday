using System.Text.Json;
using DayByDay.Api.Mcp;
using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.OAuth;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DayByDay.Api.Host.Middleware;

public sealed class ApiErrorHandlingMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, RequestCorrelation correlation)
    {
        var ct = context.RequestAborted;
        try
        {
            await next(context);
        }
        catch (Exception exception)
        {
            if (context.Response.HasStarted || ct.IsCancellationRequested)
            {
                context.Abort();
                return;
            }

            var error = MapError(exception);
            if (error.Status == StatusCodes.Status500InternalServerError)
            {
                Console.Error.WriteLine($"diagnostic {correlation.Id} {exception.GetType().Name}");
            }

            if (
                error.Status == StatusCodes.Status401Unauthorized
                && (
                    context.Request.Path == McpAccess.Path
                    || context.Request.Path == "/api/activity"
                        && context.Request.Headers.ContainsKey("Authorization")
                )
            )
            {
                context.Response.Headers.WWWAuthenticate = "Bearer realm=\"DayByDay\"";
            }

            // RFC 9728 and RFC 6750: tell an OAuth client where the resource metadata is and why it was refused.
            if (
                context.Request.Path == McpAccess.Path
                && error.Status is StatusCodes.Status401Unauthorized or StatusCodes.Status403Forbidden
                && context.RequestServices?.GetService<OAuthOptions>() is { Enabled: true } oauth
            )
            {
                // The metadata of the address the client used names that address's resource.
                var address = McpAccess.AddressUser(context);
                var metadata =
                    $"resource_metadata=\"{oauth.Issuer}{(address is { } user ? McpAddress.MetadataPath(user) : OAuthRoutes.ResourceMetadata)}\"";
                context.Response.Headers.WWWAuthenticate =
                    error.Status == StatusCodes.Status401Unauthorized
                        ? context.Request.Headers.ContainsKey("Authorization")
                            ? $"Bearer realm=\"DayByDay\", error=\"invalid_token\", {metadata}"
                            : $"Bearer realm=\"DayByDay\", {metadata}"
                        : $"Bearer error=\"insufficient_scope\", {metadata}";
            }

            context.Response.StatusCode = error.Status;
            if (context.Request.Path == McpAccess.Path)
            {
                // Machine clients get the stable code, message and details as well.
                var body = ApiErrorCatalog.Describe(error);
                await context.Response.WriteAsJsonAsync(
                    new StructuredErrorResult(
                        error.Message,
                        error.Message,
                        new(correlation.Id),
                        body.Code,
                        body.Message,
                        body.Details
                    ),
                    ct
                );
                return;
            }

            await context.Response.WriteAsJsonAsync(ApiErrorResult.Create(error.Message, correlation.Id), ct);
        }
    }

    private static ApiErrorException MapError(Exception exception) =>
        exception switch
        {
            ApiErrorException error => error,
            DbUpdateConcurrencyException
            or PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }
            or DbUpdateException
            {
                InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }
            } => ApiErrorException.Conflict,
            JsonException or BadHttpRequestException => new ApiErrorException(
                "invalid_input",
                StatusCodes.Status400BadRequest
            ),
            OperationCanceledException => ApiErrorException.Denied,
            _ => new ApiErrorException("unexpected", StatusCodes.Status500InternalServerError),
        };
}
