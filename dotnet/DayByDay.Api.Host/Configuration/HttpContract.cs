using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Models.Knowledge.Dtos.Question;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Business.Session.OAuth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace DayByDay.Api.Host.Configuration;

internal static class HttpContract
{
    public static Task DescribeSecurity(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken ct
    )
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes = new Dictionary<string, IOpenApiSecurityScheme>
        {
            ["Owner"] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.ApiKey,
                In = ParameterLocation.Cookie,
                Name = SessionCookies.Owner,
                Description = "Revocable owner session for this HTTPS origin.",
            },
            ["Csrf"] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.ApiKey,
                In = ParameterLocation.Header,
                Name = "X-CSRF",
                Description = "Token from GET /api/session with its matching cookie and exact Origin.",
            },
            ["LocalScript"] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                Description =
                    "Local scripts only. Requires the corresponding activity or knowledge read/write scope, or mail:send.",
            },
            ["GooglePush"] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                Description =
                    "Google-signed Pub/Sub token for the configured service account and audience. Connector only.",
            },
            ["CalendarChannel"] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.ApiKey,
                Name = "X-Goog-Channel-Token",
                In = ParameterLocation.Header,
                Description =
                    "The secret token that DayByDay gave Google when it started a Calendar watch channel, with the "
                    + "channel ID in X-Goog-Channel-ID. Connector only.",
            },
        };
        return Task.CompletedTask;
    }

    public static Task DescribeOperation(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken ct
    )
    {
        // Keep MVC's existing binding and validation errors. Some required action
        // arguments are absent from the inferred list of required inputs.
        foreach (var parameter in operation.Parameters?.OfType<OpenApiParameter>() ?? [])
        {
            if (parameter.In is not (ParameterLocation.Query or ParameterLocation.Header))
            {
                continue;
            }
            var input = context.Description.ParameterDescriptions.FirstOrDefault(p =>
                p.Name == parameter.Name
            );
            if (
                input?.ParameterDescriptor
                    is ControllerParameterDescriptor { ParameterInfo.HasDefaultValue: false }
                && input.ModelMetadata?.IsRequired == true
            )
            {
                parameter.Required = true;
            }
        }

        // The error middleware supplies a shared JSON envelope beyond the
        // action-specific responses documented by the owning controller.
        operation.Responses ??= new OpenApiResponses();
        var path = context.Description.RelativePath;
        var anonymous = context.Description.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any();
        var channel = path == "api/planning/sync/notify";
        // OAuth registration, tokens and metadata have no owner session and no CSRF cookie.
        var oauth = OAuthRoutes.IsMachine("/" + path, context.Description.HttpMethod ?? "");
        var push = path == "api/mail/push" || channel;
        var access = new OpenApiSecurityRequirement();
        if (push || !anonymous)
        {
            access[
                new OpenApiSecuritySchemeReference(
                    channel ? "CalendarChannel"
                        : push ? "GooglePush"
                        : "Owner",
                    context.Document
                )
            ] = [];
        }
        if (!push && !oauth && context.Description.HttpMethod != "GET")
        {
            access[new OpenApiSecuritySchemeReference("Csrf", context.Document)] = [];
        }
        operation.Security = access.Count > 0 ? [access] : [];
        if (
            path
            is "api/activity"
                or "api/questions"
                or "api/questions/tags"
                or "api/questions/{id}"
                or "api/questions/tags/{id}"
                or "api/mail/messages"
        )
        {
            operation.Security.Add(
                new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference("LocalScript", context.Document)] = [],
                }
            );
        }
        if (!anonymous || push || path == "api/session/setup")
        {
            operation.Responses.TryAdd(
                "401",
                new OpenApiResponse
                {
                    Description = "Missing or invalid credentials, expired session or closed setup.",
                }
            );
        }
        operation.Responses.TryAdd(
            "403",
            new OpenApiResponse
            {
                Description = "Invalid origin, anti-forgery check or insufficient permissions.",
            }
        );
        operation.Responses.TryAdd(
            "default",
            new OpenApiResponse
            {
                Description = "Application error with a stable code and correlation ID.",
                Content = new Dictionary<string, IOpenApiMediaType>
                {
                    ["application/json"] = new OpenApiMediaType
                    {
                        Schema = new OpenApiSchemaReference(nameof(ApiErrorResult), context.Document),
                    },
                },
            }
        );
        return Task.CompletedTask;
    }

    public static Task DescribeSchema(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken ct
    )
    {
        // The serializer accepts an omitted answer as null on both writes.
        var type = context.JsonTypeInfo.Type;
        if (type == typeof(SessionDto))
        {
            schema.Required ??= new HashSet<string>();
            schema.Required.Add("authenticated");
            schema.Required.Add("expiresUtc");
        }
        if (type == typeof(QuestionCreateRequestDto) || type == typeof(QuestionUpdateRequestDto))
        {
            schema.Required?.Remove("answer");
        }
        return Task.CompletedTask;
    }
}
