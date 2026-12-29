using System.Text.Json;
using System.Text.Json.Serialization;
using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Overview;
using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;

namespace DayByDay.Api.Mcp;

internal sealed class McpInvocation(string action, string target, string detail)
{
    private HttpContext? context;

    public string Action { get; } = action;

    // Set for a create that carries an idempotencyKey. Hash is the digest of the request without detail and key.
    public string? Key { get; init; }
    public string? Hash { get; init; }

    // What is wrong with the arguments, when they were refused before the tool could run.
    public ApiErrorException? Rejected { get; init; }

    // Whether the assistant must have read the user's questions and answers in the last hour, and the tool that reads them.
    public bool NeedsMemory { get; init; }
    public const string MemoryTool = "questions_list";

    // What today_context tells the assistant about itself.
    public TodayAssistantDto? Assistant { get; set; }

    // The user this call acts for, the assistant and its scopes.
    public required McpPrincipal Principal { get; init; }
    public string[] Scopes => Principal.Scopes;
    public Guid Id { get; private set; }
    public string Target { get; private set; } = target;
    public string Outcome { get; set; } = "Completed.";

    public static McpInvocation Current(HttpContext http) =>
        http.Items[typeof(McpInvocation)] as McpInvocation ?? throw ApiErrorException.Denied;

    public BatchOutcome<T> Batched<T>(
        T[] results,
        Func<T, bool> ok,
        Func<T, bool>? existing = null,
        string place = "in the planner"
    )
    {
        var succeeded = results.Count(ok);
        Outcome = $"Batch of {results.Length}: {succeeded} succeeded, {results.Length - succeeded} failed.";
        if (existing != null && results.Count(existing) is > 0 and var found)
        {
            Outcome += $" {found} already {place}.";
        }
        return new(succeeded, results.Length - succeeded, results);
    }

    public string CreatedTask(string id)
    {
        Target += $" task={McpTarget.Identifier(id)}";
        Outcome = Existing ? "Nothing was created. The planner already has this task." : "Task created.";
        return id;
    }

    // An event from another place takes an ID of its own, so the log names the ID in the answer.
    public string CreatedEvent(string id)
    {
        Target = $"primary event={McpTarget.Identifier(id)}";
        Outcome = Existing ? "Nothing was created. The planner already has this event." : "Event created.";
        return id;
    }

    // A create for something that is already there answers with the ID of that record.
    private bool Existing => context?.Items.ContainsKey(ExistingRecord.Key) == true;

    public string SentMail(string id, string what = "Email sent")
    {
        Outcome = $"{what}. Message {McpTarget.Identifier(id)}.";
        return id;
    }

    // An unlinked draft or label is logged against its new ID.
    public string CreatedDraft(string id)
    {
        if (Target == "mail")
        {
            Target = $"mail draft={McpTarget.Identifier(id)}";
        }
        Outcome = $"Draft {McpTarget.Identifier(id)} saved.";
        return id;
    }

    // The state says how far the message is. Queued is not sent, and nothing here says that somebody read it.
    public SmsSendResultDto QueuedText(SmsSendResultDto sent)
    {
        Outcome = $"Text message {sent.MessageId:D} is {sent.State}. The worker sends a pending one.";
        return sent;
    }

    public SmsDraftResultDto SavedText(SmsDraftResultDto draft)
    {
        Outcome = $"Text message draft {draft.Id:D} saved. Nothing was sent.";
        return draft;
    }

    public string CreatedLabel(string id)
    {
        Target = $"mail label={McpTarget.Identifier(id)}";
        Outcome = "Label created.";
        return id;
    }

    public Guid CreatedQuestion(Guid id)
    {
        Target = $"question={id:D}";
        Outcome = Existing
            ? "Nothing was created. This question is already saved. Change its answer with question_update."
            : "Question created.";
        return id;
    }

    public async Task<CallToolResult> Execute(
        HttpRequest request,
        IActivityService service,
        Func<Task<CallToolResult>> dispatch,
        CancellationToken ct
    )
    {
        context = request.HttpContext;
        if (Target.Length > 2048)
        {
            Target = "";
        }
        try
        {
            Id = await service.Start(Action, Target, detail, ct);
        }
        catch (ApiErrorException error)
        {
            // The log cannot keep the call, such as while the key that encrypts it is missing, so nothing runs.
            return Failure(ApiErrorCatalog.Describe(error));
        }
        var keys = request.HttpContext.RequestServices.GetRequiredService<IMcpIdempotencyService>();
        var reserved = false;
        var status = "failed";
        var outcome = "Tool failed. Check the current state before retrying.";
        CallToolResult response;
        try
        {
            ct.ThrowIfCancellationRequested();
            if (Rejected != null)
            {
                throw Rejected;
            }
            // Refused before the key is reserved, so the same call works once the memory was read.
            if (
                NeedsMemory
                && !await request
                    .HttpContext.RequestServices.GetRequiredService<IMcpAccessService>()
                    .HasReadMemory(ct)
            )
            {
                throw new ApiErrorException("context_required", 409)
                {
                    Details = new Dictionary<string, object?> { ["tool"] = MemoryTool },
                };
            }
            // The writes that settle this key do not stop when the client leaves.
            var earlier = Key == null ? null : await keys.Reserve(Key, Action, Hash!, ct);
            reserved = Key != null && earlier == null;
            if (earlier != null)
            {
                response = Stored.Read(earlier);
                response.Meta = new() { ["idempotentReplay"] = true };
                status = "succeeded";
                outcome = "Returned the result stored for this idempotencyKey. Nothing was created again.";
            }
            else
            {
                response = await dispatch();
                if (Existing)
                {
                    response.Content = [.. response.Content, new TextContentBlock { Text = Outcome }];
                }
                if (response.IsError == true)
                {
                    // A tool error produced by the SDK wrote nothing.
                    response = AsStructured(response);
                    if (reserved)
                    {
                        await keys.Abandon(Key!, CancellationToken.None);
                    }
                }
                else if (reserved)
                {
                    await keys.Complete(Key!, Stored.Write(response), CancellationToken.None);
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
                || Action.StartsWith("sms_", StringComparison.Ordinal)
                    ? ApiErrorCatalog.VersionConflict
                    : ApiErrorCatalog.EtagConflict
            );
            outcome = body.Message;
            response = Failure(body);
            // A rejected request changed nothing, so its key can be used again. Any other end is uncertain.
            if (reserved && error is ApiErrorException { Status: >= 400 and < 500 and not 429 })
            {
                await keys.Abandon(Key!, CancellationToken.None);
            }
        }
        finally
        {
            await Finish(service, Id, status, Target, outcome);
        }

        // An assistant that was disconnected while the tool ran must not receive the result.
        if (!McpAccess.Allows((await McpAccess.Authenticate(request, ct)).Scopes, Action))
        {
            throw ApiErrorException.Denied;
        }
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
