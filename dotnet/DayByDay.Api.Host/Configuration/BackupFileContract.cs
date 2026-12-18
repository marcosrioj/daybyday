using DayByDay.Operations.Business.Backup.Controllers;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace DayByDay.Api.Host.Configuration;

// MVC cannot infer the raw request stream or the attachment from an action signature.
internal static class BackupFileContract
{
    public static Task Describe(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken ct
    )
    {
        if (
            context.Description.ActionDescriptor is not ControllerActionDescriptor action
            || action.ControllerTypeInfo.AsType() != typeof(BackupController)
        )
        {
            return Task.CompletedTask;
        }
        var file = new OpenApiMediaType
        {
            Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" },
        };
        const string binary = "application/octet-stream";
        switch (action.ActionName)
        {
            case nameof(BackupController.Upload):
                operation.RequestBody = new OpenApiRequestBody
                {
                    Required = true,
                    Description = "DayByDay Settings backup, up to 32 MiB.",
                    Content = new Dictionary<string, IOpenApiMediaType> { [binary] = file },
                };
                break;
            case nameof(BackupController.Download):
                operation.Responses!["200"] = new OpenApiResponse
                {
                    Description = "DayByDay backup attachment.",
                    Content = new Dictionary<string, IOpenApiMediaType> { [binary] = file },
                };
                break;
        }
        return Task.CompletedTask;
    }
}
