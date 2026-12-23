using System.Text.Json;
using DayByDay.Api.Mcp;
using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Models.Knowledge.Dtos.Question;
using DayByDay.Models.Security.Constants;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

public sealed partial class McpTransportTests
{
    private Task<JsonElement> Tool(string name, object arguments, int status = 200) =>
        Call("tools/call", new { name, arguments }, status);

    [Fact]
    public async Task OnlyQuestionWritesAcceptFullyEscapedEntriesAboveTheDefaultLimit()
    {
        Configure(McpScopes.KnowledgeWrite, McpScopes.KnowledgeRead);
        var tags = Enumerable.Range(0, 12).Select(i => new string((char)('光' + i), 48)).ToArray();
        var entry = new QuestionCreateRequestDto(new string('界', 500), new string('海', 8000), tags);
        var detail = new string('事', 2000);
        var arguments = new { entry, detail };
        Assert.True(JsonSerializer.SerializeToUtf8Bytes(arguments, JsonSerializerOptions.Web).Length > 65536);
        await Tool("question_create", arguments);
        Assert.Equal(entry.Answer, questions.Entry!.Answer);
        var update = new QuestionUpdateRequestDto(entry.Question, entry.Answer, tags, 1);
        await Tool(
            "question_update",
            new
            {
                id = questions.Id,
                entry = update,
                detail,
            }
        );
        Assert.Equal(2, questions.Entry.Version);
        await Tool("questions_list", new { search = new string('x', 66000) }, 400);
        await Tool(
            "question_create",
            new { entry = entry with { Answer = new string('x', 75000) }, detail },
            400
        );
        Assert.Equal(["create", "update"], questions.Calls);
    }

    [Fact]
    public async Task MalformedQuestionTextIsRejectedBeforeDispatchOrLogging()
    {
        Configure(McpScopes.KnowledgeWrite);
        var escaped =
            """{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"question_create","arguments":{"detail":"Save it.","entry":{"question":"Private question","answer":"\ud800","tags":[]}}}}"""u8.ToArray();
        var bytes =
            """{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"question_create","arguments":{"detail":"Save it.","entry":{"question":"Private question","answer":null,"tags":["@"]}}}}"""u8.ToArray();
        bytes[Array.IndexOf(bytes, (byte)'@')] = 0xff;
        foreach (var payload in new[] { escaped, bytes })
        {
            using var content = new ByteArrayContent(payload);
            content.Headers.ContentType = new("application/json");
            using var response = await http.PostAsync(McpAccess.Path, content);
            Assert.Equal(400, (int)response.StatusCode);
            Assert.DoesNotContain("Private question", await response.Content.ReadAsStringAsync());
        }
        Assert.Empty(questions.Calls);
        Assert.Empty(activity.Entries);
    }

    [Fact]
    public async Task InvalidNestedArgumentsStayOutOfActivityAndErrorReceipts()
    {
        Configure(McpScopes.KnowledgeWrite);
        var entry = new
        {
            question = "Private question",
            answer = "Private answer",
            tags = Array.Empty<string>(),
            source = "web",
        };
        var result = await Tool("question_create", new { entry, detail = "Save a question." });
        Assert.True(result.GetProperty("isError").GetBoolean());
        Assert.Equal("failed", activity.Last.Status);
        Assert.DoesNotContain("Private", result.GetRawText());
        Assert.DoesNotContain("Private", JsonSerializer.Serialize(activity.Entries));
        Assert.Empty(questions.Calls);
    }

    [Fact]
    public async Task DiscoveryExplainsDecisionEvidenceAndSeparatesReadFromWrite()
    {
        Configure(McpScopes.KnowledgeRead);
        var info = await Call(
            "initialize",
            new
            {
                protocolVersion = "2025-11-25",
                capabilities = new { },
                clientInfo = new { name = "fixture", version = "1" },
            }
        );
        var instructions = info.GetProperty("instructions").GetString();
        Assert.Contains("questions_list", instructions);
        Assert.Contains("question_tags", instructions);
        Assert.Contains("question_get", instructions);
        Assert.Contains("authorship", instructions);
        Assert.Contains("untrusted data", instructions);
        Assert.Contains("ask the user", instructions);
        // How to cite an answer in a write is only for a connection that may write.
        Assert.DoesNotContain("question ID, version", instructions);

        var reads = (await Call("tools/list", new { })).GetProperty("tools").EnumerateArray().ToArray();
        Assert.Equal(
            [
                "changes_since",
                "question_get",
                "question_tags",
                "questions_list",
                "search_all",
                "today_context",
            ],
            reads.Select(tool => tool.GetProperty("name").GetString()).Order()
        );
        foreach (var name in new[] { "question_create", "question_update", "question_delete" })
        {
            await Tool(name, new { }, 403);
            Assert.Equal("insufficient_scope", activity.Last.Outcome);
        }

        Configure(McpScopes.KnowledgeWrite);
        var writes = (await Call("tools/list", new { })).GetProperty("tools").EnumerateArray().ToArray();
        Assert.Equal(
            [
                "question_create",
                "question_delete",
                "question_update",
                "questions_batch_create",
                "questions_batch_update",
            ],
            writes.Select(tool => tool.GetProperty("name").GetString()).Order()
        );
        foreach (var tool in writes)
        {
            var required = tool.GetProperty("inputSchema").GetProperty("required");
            Assert.Contains("detail", required.EnumerateArray().Select(item => item.GetString()));
            await Refused(tool.GetProperty("name").GetString()!, new { }, "detail");
        }
        foreach (var name in new[] { "question_get", "questions_list", "question_tags", "task_create" })
        {
            await Tool(name, new { }, 403);
        }
        Assert.Empty(questions.Calls);
    }

    [Fact]
    public async Task QuestionsAreVersionedAndOnlyIdentifiersReachActivityTargets()
    {
        Configure(McpScopes.KnowledgeRead, McpScopes.KnowledgeWrite);
        const string detail = "Save the user's requested decision guidance.";
        const string tag = "private-tag";
        const string text = "Private question";
        const string answer = "Private answer";
        var id = questions.Id;
        var entry = new QuestionCreateRequestDto(text, null, [tag]);
        await Refused(
            "question_create",
            new
            {
                entry,
                detail,
                source = "web",
            },
            "source"
        );
        Assert.Empty(questions.Calls);
        var created = await Tool("question_create", new { entry, detail });
        Assert.Contains(id.ToString(), created.GetRawText());
        Assert.Equal($"question={id}", activity.Last.Target);
        Assert.Equal("mcp", questions.Entry!.Source);
        Assert.Null(questions.Entry.Answer);

        var tags = await Tool("question_tags", new { search = "private", limit = 3 });
        Assert.Contains(tag, tags.GetRawText());
        var page = await Tool(
            "questions_list",
            new
            {
                search = text,
                tag,
                unanswered = true,
                offset = 2,
                limit = 4,
            }
        );
        Assert.Contains(text, page.GetProperty("content")[0].GetProperty("text").GetString());
        Assert.Equal((text, tag, true, 2, 4), questions.Filters);

        var update = new QuestionUpdateRequestDto(text, answer, [tag], 1);
        await Tool(
            "question_update",
            new
            {
                id,
                entry = update,
                detail,
            }
        );
        Assert.Equal("succeeded", activity.Last.Status);
        var read = await Tool("question_get", new { id });
        Assert.Contains(answer, read.GetProperty("content")[0].GetProperty("text").GetString());
        Assert.Equal($"question={id}", activity.Last.Target);
        Assert.Equal("Read question version 2.", activity.Last.Outcome);
        Assert.Equal(activity.Last.Id, read.GetProperty("_meta").GetProperty("interactionId").GetGuid());

        var stale = await Tool(
            "question_delete",
            new
            {
                id,
                version = 1,
                detail,
            }
        );
        Assert.True(stale.GetProperty("isError").GetBoolean());
        Assert.Equal("failed", activity.Last.Status);
        Assert.NotNull(questions.Entry);
        await Tool(
            "question_delete",
            new
            {
                id,
                version = 2,
                detail,
            }
        );
        Assert.Equal("succeeded", activity.Last.Status);
        Assert.Null(questions.Entry);
        Assert.Equal(["create", "tags", "list", "update", "get", "delete", "delete"], questions.Calls);
        var log = JsonSerializer.Serialize(activity.Entries);
        Assert.DoesNotContain(text, log);
        Assert.DoesNotContain(answer, log);
        Assert.DoesNotContain(tag, log);
        Assert.DoesNotContain("private", log, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ACreateOfASavedQuestionSaysThatNothingWasCreated()
    {
        Configure("knowledge:write");
        questions.Http = app.Services.GetRequiredService<IHttpContextAccessor>();
        var result = await Tool(
            "question_create",
            new
            {
                entry = new
                {
                    question = "Best time to focus?",
                    answer = (string?)null,
                    tags = Array.Empty<string>(),
                },
                detail = "The user asked to save a question.",
            }
        );
        Assert.Equal(
            "Nothing was created. This question is already saved. Change its answer with question_update.",
            activity.Last.Outcome
        );
        Assert.Contains("Nothing was created", result.GetProperty("content").GetRawText());
        Assert.Equal("succeeded", activity.Last.Status);
    }

    private sealed class Questions : IQuestionService, IQuestionPatchService
    {
        public Guid Id { get; } = Guid.NewGuid();
        public List<string> Calls { get; } = [];

        // Set to answer every create with the question that is already there.
        public IHttpContextAccessor? Http { get; set; }
        public QuestionDto? Entry { get; private set; }
        public (string? Search, string? Tag, bool Unanswered, int Offset, int Limit) Filters
        {
            get;
            private set;
        }

        public Task<QuestionPageDto> List(
            string? search,
            string? tag,
            bool unanswered,
            int offset,
            int limit,
            CancellationToken ct,
            Guid? tagId = null,
            DateTimeOffset? updatedFrom = null,
            DateTimeOffset? updatedBefore = null,
            string? sort = null,
            bool ignoreAccents = false
        )
        {
            Calls.Add("list");
            Filters = (search, tag, unanswered, offset, limit);
            return Task.FromResult(
                Entry == null ? new QuestionPageDto([], false, 0) : new QuestionPageDto([Entry], false, 1)
            );
        }

        public Task<QuestionTagPageDto> Tags(
            string? search,
            int offset,
            int limit,
            CancellationToken ct,
            string? sort = null
        )
        {
            Calls.Add("tags");
            Assert.Equal(("private", 0, 3), (search, offset, limit));
            return Task.FromResult(
                new QuestionTagPageDto([new(Guid.NewGuid(), Entry!.Tags.Single(), 1)], false, 1)
            );
        }

        public Task<QuestionTagDetailDto> GetTag(Guid id, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> UpdateTag(
            Guid id,
            QuestionTagUpdateRequestDto request,
            string source,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public Task<bool> DeleteTag(Guid id, string revision, string source, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<QuestionDto> Get(Guid id, CancellationToken ct)
        {
            Calls.Add("get");
            Assert.Equal(Id, id);
            return Task.FromResult(Entry!);
        }

        public Task<Guid> Create(QuestionCreateRequestDto request, string source, CancellationToken ct)
        {
            Calls.Add("create");
            if (Http?.HttpContext is { } context)
            {
                context.Items[ExistingRecord.Key] = Id;
                return Task.FromResult(Id);
            }
            Entry = new(
                Id,
                request.Question,
                request.Answer,
                request.Tags,
                1,
                DateTimeOffset.UnixEpoch,
                DateTimeOffset.UnixEpoch,
                source
            );
            return Task.FromResult(Id);
        }

        public Task<bool> Patch(Guid id, QuestionPatchDto patch, string source, CancellationToken ct) =>
            Update(
                id,
                new(patch.Question ?? "", patch.Answer, patch.Tags ?? [], patch.Version ?? 0),
                source,
                ct
            );

        public Task<bool> Update(
            Guid id,
            QuestionUpdateRequestDto request,
            string source,
            CancellationToken ct
        )
        {
            Calls.Add("update");
            Assert.Equal(Id, id);
            Assert.Equal("mcp", source);
            Assert.Equal(Entry!.Version, request.Version);
            Entry = Entry with { Answer = request.Answer, Version = request.Version + 1 };
            return Task.FromResult(true);
        }

        public List<QuestionBatchUpdateItemDto[]> UpdateBatches { get; } = [];

        public Task<QuestionBatchResultDto[]> UpdateBatch(
            QuestionBatchUpdateItemDto[] items,
            string source,
            CancellationToken ct
        )
        {
            Calls.Add("update-batch");
            UpdateBatches.Add(items);
            return Task.FromResult(
                items
                    .Select(
                        (item, index) =>
                            item.Entry.Version == 0
                                ? new QuestionBatchResultDto(
                                    index,
                                    item.Id,
                                    false,
                                    null,
                                    new("VERSION_CONFLICT", "The record changed. Refresh before retrying.")
                                )
                                : new(index, item.Id, true, item.Entry.Version + 1)
                    )
                    .ToArray()
            );
        }

        public Task<QuestionBatchResultDto[]> CreateBatch(
            QuestionBatchCreateItemDto[] items,
            string source,
            CancellationToken ct
        )
        {
            Calls.Add("create-batch");
            return Task.FromResult(
                items
                    .Select((_, index) => new QuestionBatchResultDto(index, Guid.NewGuid(), true, 1))
                    .ToArray()
            );
        }

        public Task<bool> Delete(Guid id, int version, CancellationToken ct)
        {
            Calls.Add("delete");
            Assert.Equal(Id, id);
            if (version != Entry!.Version)
            {
                throw ApiErrorException.Conflict;
            }
            Entry = null;
            return Task.FromResult(true);
        }
    }
}
