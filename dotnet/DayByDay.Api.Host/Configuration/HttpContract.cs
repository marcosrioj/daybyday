using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Models.Knowledge.Dtos.Question;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace DayByDay.Api.Host.Configuration;

internal static class HttpContract
{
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
        if (type == typeof(QuestionCreateRequestDto) || type == typeof(QuestionUpdateRequestDto))
        {
            schema.Required?.Remove("answer");
        }
        return Task.CompletedTask;
    }
}
