using System.Net.Http.Json;
using System.Text.Json;
using DayByDay.Api.Mcp;
using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Common.Domain;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

public sealed partial class McpTransportTests
{
    private async Task<(string Code, string Message, JsonElement Body)> Failed(string tool, object arguments)
    {
        var result = await Tool(tool, arguments);
        Assert.True(result.GetProperty("isError").GetBoolean());
        var body = ErrorBody(result);
        // The first block is still the readable message, and it is what the activity log keeps.
        var message = result.GetProperty("content")[0].GetProperty("text").GetString()!;
        Assert.Equal(message, body.GetProperty("message").GetString());
        Assert.Equal(message, activity.Last.Outcome);
        return (body.GetProperty("code").GetString()!, message, body);
    }

    // A value that breaks a rule: the answer names its field and its rule, and the rule is in the message as well.
    private async Task<string> Refused(string tool, object arguments, string field)
    {
        var (code, message, body) = await Failed(tool, arguments);
        Assert.Equal("VALIDATION_ERROR", code);
        var details = body.GetProperty("details");
        Assert.Equal(field, details.GetProperty("field").GetString());
        var reason = details.GetProperty("reason").GetString()!;
        Assert.EndsWith(reason, message);
        Assert.Equal("failed", activity.Last.Status);
        return reason;
    }

    [Fact]
    public async Task ToolFailuresCarryAStableCodeAMessageAndOptionalDetails()
    {
        Configure(
            McpScopes.PlanningWrite,
            McpScopes.EmailSend,
            McpScopes.MemoryWrite,
            McpScopes.PlanningRead
        );
        var update = new
        {
            id = "t",
            task = new
            {
                etag = "old",
                listId = "l",
                title = "T",
                description = "",
                dueDate = (string?)null,
                completed = false,
            },
            detail = "Edit.",
        };
        tasks.UpdateFailure = ApiErrorException.Conflict;
        var conflict = await Failed("task_update", update);
        Assert.Equal(
            ("ETAG_CONFLICT", "The record changed. Refresh before retrying."),
            (conflict.Code, conflict.Message)
        );

        tasks.CreateFailure = new ApiErrorException("description_too_long")
        {
            Details = new Dictionary<string, object?>
            {
                ["field"] = "description",
                ["limit"] = 8192,
                ["actual"] = 9000,
            },
        };
        var tooLong = await Failed("task_create", new { task = NewTask(), detail = "Create." });
        Assert.Equal("DESCRIPTION_TOO_LONG", tooLong.Code);
        Assert.Equal(8192, tooLong.Body.GetProperty("details").GetProperty("limit").GetInt32());
        Assert.Equal(9000, tooLong.Body.GetProperty("details").GetProperty("actual").GetInt32());

        var missing = await Failed("task_get", new { id = "missing" });
        Assert.Equal("TASK_NOT_FOUND", missing.Code);

        var email = new
        {
            to = new[] { "recipient@example.test" },
            subject = "S",
            body = "B",
        };
        messages.Failure = new ApiErrorException("email_unavailable", 502)
        {
            Details = new Dictionary<string, object?> { ["provider"] = "google" },
        };
        var provider = await Failed(
            "messages_send",
            new
            {
                email,
                detail = "Send.",
                idempotencyKey = Guid.NewGuid().ToString(),
            }
        );
        Assert.Equal("PROVIDER_ERROR", provider.Code);
        Assert.Equal("google", provider.Body.GetProperty("details").GetProperty("provider").GetString());
        messages.Failure = new ApiErrorException("email_missing", 404);
        Assert.Equal(
            "NOT_FOUND",
            (
                await Failed(
                    "messages_send",
                    new
                    {
                        email,
                        detail = "Send.",
                        idempotencyKey = Guid.NewGuid().ToString(),
                    }
                )
            ).Code
        );
        messages.Failure = new ApiErrorException("invalid_message");
        Assert.Equal(
            "VALIDATION_ERROR",
            (
                await Failed(
                    "messages_send",
                    new
                    {
                        email,
                        detail = "Send.",
                        idempotencyKey = Guid.NewGuid().ToString(),
                    }
                )
            ).Code
        );

        // A stale question version has its own code.
        var created = await Tool(
            "question_create",
            new
            {
                entry = new
                {
                    question = "Q?",
                    answer = (string?)null,
                    tags = Array.Empty<string>(),
                },
                detail = "Save.",
            }
        );
        Assert.False(created.TryGetProperty("isError", out _));
        var stale = await Failed(
            "question_delete",
            new
            {
                id = questions.Id,
                version = 99,
                detail = "Delete.",
            }
        );
        Assert.Equal("VERSION_CONFLICT", stale.Code);
    }

    // The log is written before the tool runs. Without the installation key it cannot keep what the assistant asks for.
    [Fact]
    public async Task ACallThatTheLogCannotKeepRunsNothingAndSaysWhy()
    {
        Configure(McpScopes.PlanningWrite);
        activity.StartFailure = UserKey.Unavailable;
        var result = await Tool(
            "task_create",
            new { task = new { listId = "l", title = "Pack" }, detail = "Add it." }
        );
        Assert.True(result.GetProperty("isError").GetBoolean());
        var body = ErrorBody(result);
        Assert.Equal("INTERNAL_ERROR", body.GetProperty("code").GetString());
        Assert.EndsWith("must check its installation key.", body.GetProperty("message").GetString());
        Assert.Equal(0, tasks.Creates);
        Assert.Empty(activity.Entries);
    }

    [Fact]
    public async Task RejectionsBeforeTheToolRunsAlsoCarryTheStructuredBody()
    {
        Configure(McpScopes.PlanningRead);
        var scope = await Call("tools/call", new { name = "task_create", arguments = new { } }, 403);
        Assert.Equal("FORBIDDEN", scope.GetProperty("code").GetString());
        Assert.Equal("insufficient_scope", scope.GetProperty("errorCode").GetString());
        Assert.Equal(
            McpScopes.PlanningWrite,
            scope.GetProperty("details").GetProperty("requiredScope").GetString()
        );
        Assert.True(scope.GetProperty("data").TryGetProperty("correlation", out _));

        // Arguments that are not an object cannot reach a tool, so the request itself fails.
        Configure(McpScopes.PlanningWrite);
        var list = await Call("tools/call", new { name = "task_create", arguments = new[] { 1 } }, 422);
        Assert.Equal("VALIDATION_ERROR", list.GetProperty("code").GetString());
        Assert.Equal("arguments", list.GetProperty("details").GetProperty("field").GetString());
        Assert.Equal("invalid_arguments", activity.Last.Outcome);

        http.DefaultRequestHeaders.Authorization = null;
        using var response = await http.PostAsJsonAsync(
            McpAccess.Path,
            new
            {
                jsonrpc = "2.0",
                id = 1,
                method = "tools/list",
                @params = new { },
            }
        );
        Assert.Equal(401, (int)response.StatusCode);
        var unauthorized = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("UNAUTHORIZED", unauthorized.GetProperty("code").GetString());
    }

    [Fact]
    public void TheCatalogMapsEveryInternalCodeToOneStableCode()
    {
        static string Code(
            string message,
            int status = 422,
            string conflict = ApiErrorCatalog.EtagConflict
        ) => ApiErrorCatalog.Describe(new ApiErrorException(message, status), conflict).Code;

        Assert.Equal("VALIDATION_ERROR", Code("invalid_question"));
        Assert.Equal("VALIDATION_ERROR", Code("invalid_filter"));
        Assert.Equal("VALIDATION_ERROR", Code("invalid_mcp", 400));
        Assert.Equal("NOT_FOUND", Code("question_not_found", 404));
        Assert.Equal("NOT_FOUND", Code("calendar_event_missing", 404));
        Assert.Equal("TASK_NOT_FOUND", Code("task_missing", 404));
        Assert.Equal("ETAG_CONFLICT", Code("revision_conflict", 409));
        Assert.Equal("VERSION_CONFLICT", Code("revision_conflict", 409, ApiErrorCatalog.VersionConflict));
        Assert.Equal("RATE_LIMITED", Code("rate_limit", 429));
        Assert.Equal("DESCRIPTION_TOO_LONG", Code("description_too_long"));
        Assert.Equal("IDEMPOTENCY_KEY_REUSED", Code("idempotency_key_reused", 409));
        Assert.Equal("PROVIDER_ERROR", Code("provider_busy", 503));
        Assert.Equal("PROVIDER_ERROR", Code("provider_disconnected"));
        Assert.Equal("PROVIDER_ERROR", Code("email_busy", 503));
        Assert.Equal("UNAUTHORIZED", Code("access_denied", 401));
        Assert.Equal("FORBIDDEN", Code("insufficient_scope", 403));
        Assert.Equal("CURSOR_EXPIRED", Code("cursor_expired"));
        // A record that cannot change here is no mistake in the request, and a full planner is no stale etag.
        Assert.Equal("FORBIDDEN", Code("task_read_only"));
        Assert.Equal("FORBIDDEN", Code("event_read_only"));
        Assert.Equal("PROVIDER_ERROR", Code("provider_denied"));
        Assert.Equal("NOT_FOUND", Code("nothing_to_undo", 404));
        Assert.All(["task_limit", "event_limit", "question_limit", "message_participant_limit"], code =>
            Assert.Equal("LIMIT_REACHED", Code(code, 409))
        );
        // The user's own number is a mistake in the request, and no record that changed.
        Assert.Equal("VALIDATION_ERROR", Code("sms_own_number", 409));
        Assert.Equal("INTERNAL_ERROR", Code("unexpected", 500));
        Assert.Equal(
            "INTERNAL_ERROR",
            ApiErrorCatalog.Describe(new InvalidOperationException("private")).Code
        );
        Assert.DoesNotContain(
            "private",
            ApiErrorCatalog.Describe(new InvalidOperationException("private")).Message
        );
        // The message says the rule too, because a client may show nothing else.
        var range = ApiErrorCatalog.Describe(
            ApiErrorException.Rejected("invalid_calendar_range", "to", "Use 1 to 62 days.")
        );
        Assert.Equal(
            ("VALIDATION_ERROR", "The request was rejected. Use 1 to 62 days.", "to"),
            (range.Code, range.Message, range.Details!["field"])
        );
    }
}
