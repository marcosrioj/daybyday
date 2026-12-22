using System.Text.Json;
using System.Text.Json.Serialization;
using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;

namespace DayByDay.Api.Mcp;

internal sealed class McpInvocation(string action, string target, string detail)
{
    public const string DetailHint =
        "In 1–2,000 characters explain the request and changes. If using a saved answer, cite the question ID and version and why it applies. Omit private text, credentials and raw responses.";

    public const string KeyHint =
        "Optional idempotencyKey of 1–128 visible characters, such as a UUID. Repeat the same key with the same request "
        + "within 24 hours to receive the original result and no second record. The same key with a different request "
        + "fails with IDEMPOTENCY_KEY_REUSED. Reuse the key after a timeout or a lost reply. Use a new key for a new request.";

    public string Action { get; } = action;

    // Set for a create that carries an idempotencyKey. Hash is the digest of the request without detail and key.
    public string? Key { get; init; }
    public string? Hash { get; init; }
    public string[] Scopes { get; init; } = [];

    // The user, the client and the way in. Every tool call carries them.
    public McpPrincipal? Principal { get; init; }
    public Guid Id { get; private set; }
    public string Target { get; private set; } = target;
    public string Outcome { get; set; } = "Completed.";

    public static McpInvocation Current(HttpContext http) =>
        http.Items[typeof(McpInvocation)] as McpInvocation ?? throw ApiErrorException.Denied;

    public BatchOutcome<T> Batched<T>(T[] results, Func<T, bool> ok)
    {
        var succeeded = results.Count(ok);
        Outcome = $"Batch of {results.Length}: {succeeded} succeeded, {results.Length - succeeded} failed.";
        return new(succeeded, results.Length - succeeded, results);
    }

    public string CreatedTask(string id)
    {
        Target += $" task={McpTarget.Identifier(id)}";
        Outcome = "Task created.";
        return id;
    }

    public string SentMail(string id, string what = "Email sent")
    {
        Outcome = $"{what}. Gmail message {McpTarget.Identifier(id)}.";
        return id;
    }

    // An unlinked draft or label is logged against its new Gmail ID.
    public string CreatedDraft(string id)
    {
        if (Target == "gmail")
        {
            Target = $"gmail draft={McpTarget.Identifier(id)}";
        }
        Outcome = $"Gmail draft {McpTarget.Identifier(id)} saved.";
        return id;
    }

    public string CreatedLabel(string id)
    {
        Target = $"gmail label={McpTarget.Identifier(id)}";
        Outcome = "Gmail label created.";
        return id;
    }

    public Guid CreatedQuestion(Guid id)
    {
        Target = $"question={id:D}";
        Outcome = "Question created.";
        return id;
    }

    public async Task<CallToolResult> Execute(
        HttpRequest request,
        IActivityService service,
        Func<Task<CallToolResult>> dispatch,
        CancellationToken ct
    )
    {
        if (Target.Length > 2048)
        {
            Target = "";
        }
        Id = await service.Start(Action, Target, detail, ct);
        var store =
            Key == null ? null : request.HttpContext.RequestServices.GetService<McpIdempotencyStore>();
        var reserved = false;
        var status = "failed";
        var outcome = "Tool failed. Check the current state before retrying.";
        CallToolResult response;
        try
        {
            RequireScope(request);
            ct.ThrowIfCancellationRequested();
            var decision =
                Key == null
                    ? null
                    : (store ?? throw new ApiErrorException("idempotency_unavailable", 503)).Begin(
                        (Principal ?? throw ApiErrorException.Denied).UserId,
                        Key,
                        Action,
                        Hash!
                    );
            reserved = decision != null;
            if (decision is { Replay: true })
            {
                response = Stored.Read(decision.Result!);
                response.Meta = new() { ["idempotentReplay"] = true };
                status = "succeeded";
                outcome = "Returned the result stored for this idempotencyKey. Nothing was created again.";
            }
            else
            {
                response = await dispatch();
                if (response.IsError == true)
                {
                    // A tool error produced by the SDK, such as a malformed argument, wrote nothing.
                    response = AsStructured(response);
                    if (reserved)
                    {
                        store!.Abandon(Principal!.UserId, Key!);
                    }
                }
                else if (reserved)
                {
                    store!.Complete(Principal!.UserId, Key!, Stored.Write(response));
                }
            }
            if (response.IsError == true)
            {
                // Handled above. Keep the failed status and the error text as the outcome.
                outcome = (response.Content.FirstOrDefault() as TextContentBlock)?.Text ?? outcome;
            }
            else if (status != "succeeded")
            {
                status = "succeeded";
                outcome = Outcome;
            }
            if (response.IsError == true && ct.IsCancellationRequested)
            {
                status = "cancelled";
                outcome = "Call cancelled. Verify the current state.";
            }
        }
        catch (OperationCanceledException)
        {
            status = "cancelled";
            outcome = "Call cancelled. Verify the current state.";
            throw;
        }
        catch (Exception error)
        {
            // Return the log reference even when a service throws. Keep exception text private.
            var body = ApiErrorCatalog.Describe(
                error,
                Action.StartsWith("question", StringComparison.Ordinal)
                    ? ApiErrorCatalog.VersionConflict
                    : ApiErrorCatalog.EtagConflict
            );
            outcome = body.Message;
            response = Failure(body);
            // A rejected request changed nothing, so its key can be used again. Any other end is uncertain.
            if (reserved && error is ApiErrorException { Status: >= 400 and < 500 and not 429 })
            {
                store!.Abandon(Principal!.UserId, Key!);
            }
        }
        finally
        {
            await Finish(service, Id, status, Target, outcome);
        }

        // A change to the key or scopes in flight must prevent disclosure of the result.
        RequireScope(request);
        response.Meta ??= new();
        response.Meta["interactionId"] = Id.ToString();
        response.Content =
        [
            .. response.Content,
            new TextContentBlock
            {
                Text = $"Interaction {Id}. Use activity_list to review it or activity_append to add details.",
            },
        ];
        return response;
    }

    private static readonly JsonSerializerOptions ErrorJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    // The first block keeps the readable message. The second carries {code, message, details?} for the agent.
    private static CallToolResult Failure(ApiErrorBody body) =>
        new()
        {
            IsError = true,
            Content =
            [
                new TextContentBlock { Text = body.Message },
                new TextContentBlock { Text = JsonSerializer.Serialize(body, ErrorJson) },
            ],
        };

    // A failure raised before the tool ran has a message only. Give it a code as well.
    private static CallToolResult AsStructured(CallToolResult response) =>
        response.Content.Count >= 2 && response.Content[1] is TextContentBlock { Text: ['{', ..] }
            ? response
            : Failure(
                new(
                    ApiErrorCatalog.ValidationError,
                    (response.Content.FirstOrDefault() as TextContentBlock)?.Text
                        ?? ApiErrorCatalog.DefaultMessage
                )
            );

    private void RequireScope(HttpRequest request)
    {
        if (!McpAccess.Allows(McpAccess.CheckBearer(request), Action))
        {
            throw ApiErrorException.Denied;
        }
    }

    public static async Task Finish(
        IActivityService service,
        Guid id,
        string status,
        string target,
        string outcome
    )
    {
        // Client cancellation cannot cancel the final audit write.
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await service.Finish(id, status, target, outcome, deadline.Token);
    }
}
