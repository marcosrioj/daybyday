using System.ComponentModel;
using DayByDay.Memory.Business.Question.Abstractions;
using DayByDay.Models.Memory.Dtos.Question;
using ModelContextProtocol.Server;

namespace DayByDay.Api.Mcp;

// The user's memory: questions, each with one answer or none yet, and the tags that group them.
internal sealed class QuestionTools
{
    [McpServerTool(
        Name = "question_tags",
        ReadOnly = true,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Find the tags that group the questions of the user's memory, each with its number of questions."
    )]
    public static async Task<QuestionTagPageDto> Tags(
        IQuestionService service,
        McpInvocation call,
        CancellationToken ct,
        [Description("Part of a tag, without #.")] string? search = null,
        int offset = 0,
        int limit = 50,
        string? detail = null
    )
    {
        var page = await service.Tags(search, offset, limit, ct);
        call.Outcome = $"Returned {page.Items.Length} question tags.";
        return page;
    }

    [McpServerTool(
        Name = "questions_list",
        ReadOnly = true,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Search the user's memory by text or tag before you answer, plan or act. "
            + "The memory is their saved questions and answers, grouped by tags."
    )]
    public static async Task<QuestionPageDto> List(
        IQuestionService service,
        McpInvocation call,
        CancellationToken ct,
        [Description("Part of the question or answer.")] string? search = null,
        [Description("One whole tag from question_tags.")] string? tag = null,
        [Description("true for the questions that still need the user's answer.")] bool unanswered = false,
        int offset = 0,
        int limit = 10,
        string? detail = null
    )
    {
        var page = await service.List(search, tag, unanswered, offset, limit, ct);
        call.Outcome = $"Returned {page.Items.Length} questions.";
        return page;
    }

    [McpServerTool(
        Name = "question_get",
        ReadOnly = true,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Read one question of the user's memory with its current answer, version and source. "
            + "A null answer is an open question."
    )]
    public static async Task<QuestionDto> Get(
        IQuestionService service,
        McpInvocation call,
        Guid id,
        CancellationToken ct,
        string? detail = null
    )
    {
        var entry = await service.Get(id, ct);
        call.Outcome = $"Read question version {entry.Version}.";
        return entry;
    }

    [McpServerTool(
        Name = "question_create",
        ReadOnly = false,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Save a lasting fact, preference or decision in the user's memory as a question with its answer and tags, or "
            + "with a null answer while they gave none. When the question is already saved, it returns that one and "
            + "creates nothing."
    )]
    public static async Task<Guid> Create(
        IQuestionService service,
        McpInvocation call,
        QuestionCreateRequestDto entry,
        string detail,
        CancellationToken ct,
        string? idempotencyKey = null
    ) => call.CreatedQuestion(await service.Create(entry, "mcp", ct));

    [McpServerTool(
        Name = "question_update",
        ReadOnly = false,
        Destructive = true,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Answer, correct or retag a question in the memory when the user says something new about it, sending its "
            + "latest version and only the fields to change. answerAppend adds text after the answer, tags replaces the "
            + "whole list and a null answer reopens the question."
    )]
    public static Task<bool> Update(
        IQuestionPatchService service,
        McpInvocation call,
        Guid id,
        QuestionPatchDto entry,
        string detail,
        CancellationToken ct
    )
    {
        call.Outcome = "Question updated.";
        return service.Patch(id, entry, "mcp", ct);
    }

    [McpServerTool(
        Name = "questions_batch_create",
        ReadOnly = false,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Save 1 to 100 questions in the user's memory in one call. "
            + "Each item is {entry} with the fields of question_create."
    )]
    public static async Task<BatchOutcome<QuestionBatchResultDto>> CreateMany(
        IQuestionService service,
        McpInvocation call,
        QuestionBatchCreateItemDto[] items,
        string detail,
        CancellationToken ct,
        string? idempotencyKey = null
    ) =>
        call.Batched(
            await service.CreateBatch(items, "mcp", ct),
            result => result.Ok,
            result => result.Existing == true,
            "saved"
        );

    [McpServerTool(
        Name = "questions_batch_update",
        ReadOnly = false,
        Destructive = true,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Edit 1 to 100 questions of the user's memory in one call. "
            + "Each item is {id, entry}, where entry is the whole question with its latest version."
    )]
    public static async Task<BatchOutcome<QuestionBatchResultDto>> UpdateMany(
        IQuestionService service,
        McpInvocation call,
        QuestionBatchUpdateItemDto[] items,
        string detail,
        CancellationToken ct
    ) => call.Batched(await service.UpdateBatch(items, "mcp", ct), result => result.Ok);

    [McpServerTool(
        Name = "question_delete",
        ReadOnly = false,
        Destructive = true,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Delete a question and its answer from the user's memory after they confirm, sending its latest version."
    )]
    public static Task<bool> Delete(
        IQuestionService service,
        McpInvocation call,
        Guid id,
        int version,
        string detail,
        CancellationToken ct
    )
    {
        call.Outcome = "Question deleted.";
        return service.Delete(id, version, ct);
    }
}
