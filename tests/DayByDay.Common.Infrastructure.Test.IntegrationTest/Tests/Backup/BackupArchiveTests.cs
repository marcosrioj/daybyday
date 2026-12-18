using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DayByDay.Automation.Common.Domain.BusinessRules.Routine;
using DayByDay.Automation.Common.Persistence.Entities;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Security.Common.Persistence.Activity;
using DayByDay.Security.Common.Persistence.Entities;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Backup;

public sealed class BackupArchiveTests
{
    private static readonly DateTimeOffset NowUtc = DateTimeOffset.UnixEpoch.AddYears(55);

    [Fact]
    public void PreviousActivityArchiveKeepsItsOriginalBytesAndChecksum()
    {
        var data = """
            {"createdUtc":"2025-01-01T00:00:00+00:00","routines":[],"runs":[],"activity":[
            {"id":"12345678-1234-1234-1234-123456789abc","interactionId":null,"source":"mcp",
            "action":"task_update","status":"started","target":"","detail":"","outcome":"",
            "startedUtc":"2025-01-01T00:00:00+00:00","finishedUtc":null}],
            "questions":[],"tags":[],"questionTags":[]}
            """.ReplaceLineEndings("");
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(data)));
        var file = Encoding.UTF8.GetBytes(
            $$$"""{"format":"daybyday","version":1,"sha256":"{{{digest}}}","data":{{{data}}}}"""
        );
        var copy = BackupArchive.Decode(file);
        Assert.Null(Assert.Single(copy.Activity).ChangesJson);
        Assert.Equal(file, BackupArchive.Encode(copy));
    }

    [Theory]
    [InlineData("api", "question_update")]
    [InlineData("web", "routine_update")]
    [InlineData("mcp", "task_completion")]
    public void ChangesSurviveRestoreAlongsideLinkedDetails(string source, string action)
    {
        var data = Sample();
        var row = data.Activity[1];
        row.Source = source;
        row.Action = action;
        row.Status = "succeeded";
        row.FinishedUtc = NowUtc;
        row.ChangesJson = ActivityChanges.Encode([
            new("Title", "Example", "Updated"),
            new("Note", null, "Second line\nCafé"),
        ]);
        var bytes = BackupArchive.Encode(data);
        var copy = BackupArchive.Decode(bytes);
        Assert.Equal(row.Id, copy.Activity[0].InteractionId);
        Assert.Null(copy.Activity[0].ChangesJson);
        Assert.Equal(row.ChangesJson, copy.Activity[1].ChangesJson);
        Assert.Equal(bytes, BackupArchive.Encode(copy));
    }

    [Fact]
    public void RejectsMisplacedOrMalformedChangesEvenWithRecomputedDigest()
    {
        var data = Sample();
        var row = data.Activity[1];
        row.Action = "question_delete";
        row.Source = "web";
        row.Status = "succeeded";
        row.FinishedUtc = NowUtc;
        Reject(WithDigest(data));
        row.ChangesJson = """[{"field":"Answer","before":"old"}]""";
        Reject(WithDigest(data));
        row.ChangesJson = ActivityChanges.Encode([new("Answer", "old", null)]);
        data.Activity[0].ChangesJson = row.ChangesJson;
        Reject(WithDigest(data));
        data.Activity[0].ChangesJson = null;
        row.Source = "mcp";
        row.Status = "failed";
        Reject(WithDigest(data));
        row.Status = "succeeded";
        row.Action = "questions_list";
        Reject(WithDigest(data));
    }

    [Fact]
    public void RestoresFlatRecordsAndOrderedLinksWithoutSerializingNavigationGraphs()
    {
        var snapshot = Sample();
        var bytes = BackupArchive.Encode(snapshot);
        var copy = BackupArchive.Decode(bytes);

        Assert.Equal(snapshot.CreatedUtc, copy.CreatedUtc);
        Assert.Equal(snapshot.Routines[0].Definition, Assert.Single(copy.Routines).Definition);
        Assert.Equal(snapshot.Runs[0].Ticket, Assert.Single(copy.Runs).Ticket);
        Assert.Equal(copy.Activity[1].Id, copy.Activity[0].InteractionId);
        var question = Assert.Single(copy.Questions);
        var tag = Assert.Single(copy.Tags);
        var link = Assert.Single(copy.QuestionTags);
        Assert.Equal("Café", question.Answer);
        Assert.Equal("work", tag.Name);
        Assert.Equal((question.Id, tag.Id, 0), (link.QuestionId, link.TagId, link.Position));
        Assert.Empty(question.QuestionTags);
        Assert.Empty(tag.QuestionTags);
        Assert.Equal(bytes, BackupArchive.Encode(copy));
    }

    [Fact]
    public void ChecksFileTypeVersionChecksumAndSchemaBeforeRestore()
    {
        var json = Encoding.UTF8.GetString(BackupArchive.Encode(Sample()));
        string[] invalid =
        [
            "",
            "PGDMP",
            "null",
            "{}",
            json[..^1],
            json + "{}",
            json.Replace("daybyday", "foreign"),
            json.Replace("\"version\":1", "\"version\":2"),
            json.Replace("\"work\"", "\"home\""),
            json.Replace("\"data\":", "\"data\":{},\"data\":"),
            json.Replace("\"questions\":[", "\"questions\":[null,"),
            json.Replace("\"position\":0", "\"position\":0,\"position\":0"),
            json.Replace("\"position\":0", "\"position\":0,\"tag\":null"),
            json.Replace(",\"position\":0", ""),
            json.Replace("\"position\":0", "\"position\":\"0\""),
            json.Replace("\"source\":\"api\"", "\"source\":null"),
            json.Replace("\"tags\":[", "\"tags\":[null,"),
            json.Replace("\"answer\":", "\"answer\":null,\"answer\":"),
            json.Replace("\"questions\":[", "\"questions\":null,\"other\":["),
            json.Replace("\"work\"", "\"\\uD800\""),
            json.Replace("+00:00", ""),
        ];
        foreach (var input in invalid)
        {
            Assert.NotEqual(json, input);
            Reject(Encoding.UTF8.GetBytes(input));
        }
    }

    [Fact]
    public void BadRelationalDataIsRejectedEvenWithARecomputedDigest()
    {
        var data = Sample();
        var link = data.QuestionTags[0];
        Reject(WithDigest(data with { Routines = [] }));
        Reject(WithDigest(data with { Runs = [data.Runs[0], data.Runs[0]] }));
        Reject(WithDigest(data with { Questions = [] }));
        Reject(WithDigest(data with { Tags = [] }));
        Reject(WithDigest(data with { QuestionTags = [] }));
        Reject(WithDigest(data with { QuestionTags = [link, link] }));
        var gap = new QuestionTag
        {
            QuestionId = link.QuestionId,
            TagId = link.TagId,
            Position = 1,
        };
        Reject(WithDigest(data with { QuestionTags = [gap] }));
        Reject(WithDigest(data with { Activity = [data.Activity[0]] }));
        data.Activity[0].InteractionId = data.Activity[0].Id;
        Reject(WithDigest(data));
    }

    [Fact]
    public void RejectsInvalidValuesWithARecomputedDigest()
    {
        var data = Sample();
        data.Questions[0].Question = new string('q', 501);
        Reject(WithDigest(data));
        data = Sample();
        data.Tags[0] = new Tag { Id = data.Tags[0].Id, Name = "Not normalized" };
        Reject(WithDigest(data));
        data = Sample();
        data.Activity[0].Detail = "Invalid\0text";
        Reject(WithDigest(data));
        data = Sample();
        data.Activity[0].Source = "unknown";
        Reject(WithDigest(data));
        data = Sample();
        data.Activity[0].FinishedUtc = null;
        Reject(WithDigest(data));
        data = Sample();
        data.Runs[0].Status = "unknown";
        Reject(WithDigest(data));
        data = Sample();
        data.Runs[0].Ticket = data.Runs[0].Ticket.Replace("\"Version\":1", "\"Version\":1,\"Version\":1");
        Reject(WithDigest(data));
        data = Sample();
        data.Routines[0].Definition = data.Routines[0].Definition.Replace("0 8 * * *", "bad");
        Reject(WithDigest(data));
        data = Sample();
        data.Routines[0].Definition = data.Routines[0].Definition.Replace("\"Paused\":true,", "");
        Reject(WithDigest(data));
        Reject(WithDigest(Sample() with { CreatedUtc = NowUtc.ToOffset(TimeSpan.FromHours(2)) }));
    }

    [Fact]
    public void LimitsInputBeforeParsing()
    {
        var error = Assert.Throws<ApiErrorException>(() =>
            BackupArchive.Decode(new byte[BackupArchive.MaxBytes + 1])
        );
        Assert.Equal(413, error.Status);
        Assert.Equal("backup_too_large", error.Message);
    }

    [Fact]
    public void RejectsAnOversizedExportEvenWhenIndividualRecordsAreValid()
    {
        var answer = new string('é', 8000);
        var questions = Enumerable
            .Range(0, 705)
            .Select(_ => new QuestionEntry
            {
                Id = Guid.NewGuid(),
                Version = 1,
                Question = "Example?",
                Answer = answer,
                CreatedUtc = NowUtc,
                UpdatedUtc = NowUtc,
                Source = "web",
            })
            .ToArray();
        var snapshot = new BackupSnapshot(NowUtc, [], [], [], questions, [], []);
        var error = Assert.Throws<ApiErrorException>(() => BackupArchive.Encode(snapshot));
        Assert.Equal(413, error.Status);
        Assert.Equal("backup_too_large", error.Message);
    }

    private static void Reject(byte[] bytes)
    {
        var error = Assert.Throws<ApiErrorException>(() => BackupArchive.Decode(bytes));
        Assert.Equal(422, error.Status);
        Assert.Equal("invalid_backup", error.Message);
    }

    private static byte[] WithDigest(BackupSnapshot data)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(data, ArchiveJson.File);
        var sha256 = Convert.ToHexString(SHA256.HashData(payload));
        return JsonSerializer.SerializeToUtf8Bytes(
            new
            {
                format = "daybyday",
                version = 1,
                sha256,
                data,
            },
            ArchiveJson.File
        );
    }

    private static BackupSnapshot Sample()
    {
        var routine = RoutineRules.Prepare(
            Guid.NewGuid(),
            0,
            "plan",
            "Plan",
            "0 8 * * *",
            "UTC",
            true,
            NowUtc
        );
        var schedule = new RoutineRow
        {
            Id = routine.Id,
            Version = routine.Version,
            Definition = JsonSerializer.Serialize(routine),
        };
        var run = new RunRow
        {
            Id = Guid.NewGuid(),
            RoutineId = routine.Id,
            ScheduledUtc = NowUtc,
            Status = "queued",
            Ticket = JsonSerializer.Serialize(
                new
                {
                    RoutineId = routine.Id,
                    routine.Version,
                    routine.Kind,
                    routine.Zone,
                    At = NowUtc.AddTicks(4),
                    Simulate = true,
                    Late = false,
                }
            ),
        };
        var call = new ActivityEntry
        {
            Id = Guid.NewGuid(),
            Action = "questions_list",
            Source = "mcp",
            Status = "started",
            Detail = "",
            Target = "",
            Outcome = "",
            StartedUtc = NowUtc,
        };
        var addition = new ActivityEntry
        {
            Id = Guid.NewGuid(),
            InteractionId = call.Id,
            Action = "activity_append",
            Source = "web",
            Status = "succeeded",
            Detail = "Checking decisions.",
            Target = call.Id.ToString(),
            Outcome = "Detail added.",
            StartedUtc = NowUtc,
            FinishedUtc = NowUtc,
        };
        var question = new QuestionEntry
        {
            Id = Guid.NewGuid(),
            Version = 2,
            Question = "Where?",
            Answer = "Café",
            CreatedUtc = NowUtc,
            UpdatedUtc = NowUtc,
            Source = "api",
        };
        var tag = new Tag { Id = Guid.NewGuid(), Name = "work" };
        var link = new QuestionTag
        {
            QuestionId = question.Id,
            Question = question,
            TagId = tag.Id,
            Tag = tag,
            Position = 0,
        };
        question.QuestionTags.Add(link);
        tag.QuestionTags.Add(link);
        return new BackupSnapshot(NowUtc, [schedule], [run], [addition, call], [question], [tag], [link]);
    }
}
