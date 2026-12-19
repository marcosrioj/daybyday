using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using Microsoft.AspNetCore.Http;
using ModelContextProtocol.Protocol;

namespace DayByDay.Api.Mcp;

internal sealed class McpInvocation(string action, string target, string detail)
{
    public const string DetailHint =
        "In 1–2,000 characters explain the request and changes. If using a saved answer, cite the question ID and version and why it applies. Omit private text, credentials and raw responses.";

    public string Action { get; } = action;
    public Guid Id { get; private set; }
    public string Target { get; private set; } = target;
    public string Outcome { get; set; } = "Completed.";

    public static McpInvocation Current(HttpContext http) =>
        http.Items[typeof(McpInvocation)] as McpInvocation ?? throw ApiErrorException.Denied;

    public string CreatedTask(string id)
    {
        Target += $" task={McpTarget.Identifier(id)}";
        Outcome = "Google task created.";
        return id;
    }

    public string SentMail(string id)
    {
        Outcome = $"Email sent. Gmail message {McpTarget.Identifier(id)}.";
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
        var status = "failed";
        var outcome = "Tool failed. Check the current state before retrying.";
        CallToolResult response;
        try
        {
            RequireScope(request);
            ct.ThrowIfCancellationRequested();
            response = await dispatch();
            if (response.IsError != true)
            {
                status = "succeeded";
                outcome = Outcome;
            }
            else if (ct.IsCancellationRequested)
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
            outcome = error switch
            {
                ApiErrorException { Message: "google_tasks_disconnected" } => "Google Tasks disconnected.",
                ApiErrorException { Message: "interaction_not_found" } => "Interaction not found.",
                ApiErrorException { Message: "gmail_disconnected" } =>
                    "Gmail is not connected. The owner must allow Gmail in Settings.",
                ApiErrorException { Message: "gmail_send_unconfirmed" } =>
                    "Gmail did not confirm the message. Check Sent mail before trying again.",
                ApiErrorException { Message: "invalid_mail_attachment" } =>
                    "An attachment was rejected. Give each file a name without quotes or slashes and exactly one of "
                        + "text or standard base64 content, with at most 10 files.",
                ApiErrorException { Message: "blocked_mail_attachment" } =>
                    "Gmail blocks this file type. Send the content in another format.",
                ApiErrorException { Message: "mail_attachments_too_large" } =>
                    "The attachments exceed 10 MB in total. Send fewer or smaller files.",
                ApiErrorException { Status: 409 } => "The record changed. Refresh before retrying.",
                ApiErrorException { Status: 404 } => "Record not found.",
                ApiErrorException { Status: 422 } =>
                    "The request was rejected. Check the tool arguments and permissions.",
                _ => outcome,
            };
            response = new CallToolResult
            {
                IsError = true,
                Content = [new TextContentBlock { Text = outcome }],
            };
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
