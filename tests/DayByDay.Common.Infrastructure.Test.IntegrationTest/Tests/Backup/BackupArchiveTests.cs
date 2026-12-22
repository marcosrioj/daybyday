using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Persistence.Activity;
using DayByDay.Security.Common.Persistence.Entities;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Backup;

public sealed class BackupArchiveTests
{
    private static readonly DateTimeOffset NowUtc = DateTimeOffset.UnixEpoch.AddYears(55);

    [Fact]
    public void PreviousArchiveChecksAllOriginalDataButRestoresOnlySupportedTables()
    {
        var data = """
            {"createdUtc":"2025-01-01T00:00:00+00:00","routines":[{"definition":"legacy"}],
            "runs":[{"scheduledUtc":"2025-01-01T00:00:00+00:00"}],"activity":[
            {"id":"12345678-1234-1234-1234-123456789abc","interactionId":null,"source":"mcp",
            "action":"task_update","status":"started","target":"","detail":"","outcome":"",
            "startedUtc":"2025-01-01T00:00:00+00:00","finishedUtc":null}],
            "questions":[{"id":"12345678-1234-1234-1234-123456789abc","question":"Where?","answer":"Here",
            "version":1,"createdUtc":"2025-01-01T00:00:00+00:00","updatedUtc":"2025-01-01T00:00:00+00:00",
            "source":"web"}],"tags":[],"questionTags":[]}
            """.ReplaceLineEndings("");
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(data)));
        var file = Encoding.UTF8.GetBytes(
            $$$"""{"format":"daybyday","version":1,"sha256":"{{{digest}}}","data":{{{data}}}}"""
        );
        var copy = BackupArchive.Decode(file);
        Assert.Null(Assert.Single(copy.Activity).ChangesJson);
        Assert.Equal("Here", Assert.Single(copy.Questions).Answer);
        Reject(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(file).Replace("legacy", "changed")));
        Assert.Null(copy.Settings);
        var updated = JsonElement.Parse(BackupArchive.Encode(copy));
        Assert.Equal(4, updated.GetProperty("version").GetInt32());
        Assert.False(updated.GetProperty("data").TryGetProperty("routines", out _));
        Assert.False(updated.GetProperty("data").TryGetProperty("runs", out _));
        Assert.Equal(JsonValueKind.Null, updated.GetProperty("data").GetProperty("settings").ValueKind);
        Assert.Equal(JsonValueKind.Null, updated.GetProperty("data").GetProperty("planning").ValueKind);
    }

    [Fact]
    public void PlanningDataAndQuestionHistorySurviveTheArchiveAndAreCheckedForReferences()
    {
        var user = Guid.NewGuid();
        var list = new TaskListEntry
        {
            Id = Guid.NewGuid(),
            UserId = user,
            Title = "Inbox",
            Version = 1,
            CreatedUtc = NowUtc,
            UpdatedUtc = NowUtc,
            SyncState = "local_only",
        };
        var calendar = new CalendarEntry
        {
            Id = Guid.NewGuid(),
            UserId = user,
            Title = "Main",
            Zone = "UTC",
            Primary = true,
            Version = 1,
            CreatedUtc = NowUtc,
            UpdatedUtc = NowUtc,
            SyncState = "local_only",
        };
        var parent = Task(user, list.Id, null);
        var child = Task(user, list.Id, parent.Id);
        var bytes = "notes"u8.ToArray();
        var planning = new PlanningBackup(
            [list],
            [calendar],
            [child, parent],
            [
                new TaskItemEntry
                {
                    Id = Guid.NewGuid(),
                    UserId = user,
                    TaskId = parent.Id,
                    Text = "Step",
                    Version = 1,
                    CreatedUtc = NowUtc,
                    UpdatedUtc = NowUtc,
                },
            ],
            [
                new EventEntry
                {
                    Id = Guid.NewGuid(),
                    UserId = user,
                    CalendarId = calendar.Id,
                    Title = "Review",
                    Description = "",
                    Location = "",
                    Visibility = "default",
                    Transparency = "opaque",
                    ReminderMode = "default",
                    RemindersJson = "[]",
                    AttendeesJson = "[]",
                    Source = "web",
                    Version = 1,
                    CreatedUtc = NowUtc,
                    UpdatedUtc = NowUtc,
                    SyncState = "local_only",
                },
            ],
            [
                new AttachmentEntry
                {
                    Id = Guid.NewGuid(),
                    UserId = user,
                    OwnerKind = "task",
                    OwnerId = parent.Id,
                    FileName = "notes.txt",
                    ContentType = "text/plain",
                    SizeBytes = bytes.Length,
                    Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)),
                    Content = bytes,
                    CreatedUtc = NowUtc,
                },
            ],
            [
                new RecordVersionEntry
                {
                    Id = Guid.NewGuid(),
                    UserId = user,
                    Kind = "task",
                    RecordId = parent.Id,
                    RecordVersion = 1,
                    Operation = "create",
                    OperationId = Guid.NewGuid(),
                    Source = "web",
                    AfterJson = "{}",
                    CreatedUtc = NowUtc,
                },
            ]
        );
        var step = new QuestionVersionEntry
        {
            Id = Guid.NewGuid(),
            QuestionId = Guid.NewGuid(),
            RecordVersion = 1,
            Operation = "create",
            OperationId = Guid.NewGuid(),
            Source = "web",
            AfterJson = "{}",
            CreatedUtc = NowUtc,
        };
        var snapshot = Sample() with { Planning = planning, QuestionVersions = [step] };

        var copy = BackupArchive.Decode(BackupArchive.Encode(snapshot));
        Assert.Equal(2, copy.Planning!.Tasks.Length);
        Assert.Equal(bytes, Assert.Single(copy.Planning.Attachments).Content);
        Assert.Equal(step.Id, Assert.Single(copy.QuestionVersions!).Id);

        // A task in a missing list, a missing parent, a changed attachment and a changed size are not restorable.
        Reject(
            WithDigest(
                snapshot with
                {
                    Planning = planning with { Tasks = [Task(user, Guid.NewGuid(), null)] },
                }
            )
        );
        Reject(
            WithDigest(
                snapshot with
                {
                    Planning = planning with { Tasks = [Task(user, list.Id, Guid.NewGuid())] },
                }
            )
        );
        Reject(
            WithDigest(
                snapshot with
                {
                    Planning = planning with { Attachments = [Changed(planning.Attachments[0])] },
                }
            )
        );
        Reject(
            WithDigest(
                snapshot with
                {
                    Planning = planning with { Tasks = [Task(user, list.Id, null, "unknown")] },
                }
            )
        );
    }

    private static AttachmentEntry Changed(AttachmentEntry row) =>
        new()
        {
            Id = row.Id,
            UserId = row.UserId,
            OwnerKind = row.OwnerKind,
            OwnerId = row.OwnerId,
            FileName = row.FileName,
            ContentType = row.ContentType,
            SizeBytes = row.SizeBytes,
            Sha256 = row.Sha256,
            Content = "other"u8.ToArray(),
            CreatedUtc = row.CreatedUtc,
        };

    private static TaskEntry Task(Guid user, Guid list, Guid? parent, string state = "local_only") =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = user,
            ListId = list,
            ParentId = parent,
            Title = "Task",
            Description = "",
            RemindersJson = "[]",
            LinksJson = "[]",
            Source = "web",
            Version = 1,
            CreatedUtc = NowUtc,
            UpdatedUtc = NowUtc,
            SyncState = state,
        };

    [Fact]
    public void VersionThreeArchivesRestoreRecordsAndSettingsAndLeavePlanningAlone()
    {
        var sample = Sample();
        var data = new SnapshotV3(
            sample.CreatedUtc,
            sample.Activity,
            sample.Questions,
            sample.Tags,
            sample.QuestionTags,
            sample.Settings
        );
        var file = Envelope(3, data);
        var copy = BackupArchive.Decode(file);
        Assert.Equal(sample.Settings, copy.Settings);
        Assert.Null(copy.Planning);
        Assert.Null(copy.QuestionVersions);
        // A version 4 file cannot pass as version 3, and version 3 keeps its own checksum.
        Reject(Envelope(3, sample));
        var text = Encoding.UTF8.GetString(file);
        Reject(Encoding.UTF8.GetBytes(text.Replace("\"work\"", "\"home\"")));
    }

    [Fact]
    public void VersionTwoArchivesRestoreRecordsAndKeepCurrentSettings()
    {
        var sample = Sample();
        var data = new SnapshotV2(
            sample.CreatedUtc,
            sample.Activity,
            sample.Questions,
            sample.Tags,
            sample.QuestionTags
        );
        var file = Envelope(2, data);
        var copy = BackupArchive.Decode(file);
        Assert.Null(copy.Settings);
        Assert.Equal(sample.Activity.Select(row => row.Id), copy.Activity.Select(row => row.Id));
        Assert.Equal("Café", Assert.Single(copy.Questions).Answer);

        // A version 4 file cannot pass as version 2, and version 2 keeps its own checksum.
        Reject(Envelope(2, sample));
        var text = Encoding.UTF8.GetString(file);
        Assert.Contains("\"work\"", text);
        Reject(Encoding.UTF8.GetBytes(text.Replace("\"work\"", "\"home\"")));
        var json = Encoding.UTF8.GetString(BackupArchive.Encode(sample));
        Reject(Encoding.UTF8.GetBytes(json.Replace("\"version\":4", "\"version\":2")));
    }

    [Fact]
    public void SettingsSurviveTheArchiveWithoutCredentials()
    {
        var snapshot = Sample();
        var bytes = BackupArchive.Encode(snapshot);
        var copy = BackupArchive.Decode(bytes);
        Assert.Equal(snapshot.Settings, copy.Settings);
        Assert.Equal(bytes, BackupArchive.Encode(copy));
        var settings = JsonElement.Parse(bytes).GetProperty("data").GetProperty("settings");
        // OpenAI is the host's choice, so a new archive carries no section for it.
        Assert.Equal(["mail"], settings.EnumerateObject().Select(property => property.Name).ToArray());
        Assert.Equal(
            ["topic", "subscription", "serviceAccount", "triageEnabled", "taskListId", "zone"],
            settings.GetProperty("mail").EnumerateObject().Select(property => property.Name).ToArray()
        );
        var json = Encoding.UTF8.GetString(bytes);
        Reject(Encoding.UTF8.GetBytes(json.Replace("\"zone\":", "\"key\":\"sk-fixture\",\"zone\":")));
        // Any edit to the settings breaks the digest.
        Reject(Encoding.UTF8.GetBytes(json.Replace("daybyday-mail", "other-mail")));
    }

    private static readonly BackupLegacyOpenAiSettings Legacy = new(
        "chatgpt",
        "sample-model",
        "low",
        null,
        null
    );

    [Fact]
    public void AnArchiveWithTheEarlierOpenAiSectionStillOpensAndTheSectionIsIgnored()
    {
        var mail = Sample().Settings!.Mail;
        var earlier = Sample() with { Settings = new BackupSettings(mail, Legacy) };
        var decoded = BackupArchive.Decode(WithDigest(earlier));
        Assert.Equal(Legacy, decoded.Settings!.OpenAi);
        Assert.Equal(mail, decoded.Settings.Mail);
        // The configuration writer reads only Mail, so nothing of the section is applied.
        Assert.Equal(
            ["mail"],
            JsonElement
                .Parse(BackupArchive.Encode(Sample()))
                .GetProperty("data")
                .GetProperty("settings")
                .EnumerateObject()
                .Select(p => p.Name)
                .ToArray()
        );
    }

    [Fact]
    public void RejectsMalformedSettingsWithARecomputedDigest()
    {
        var settings = Sample().Settings!;
        BackupSettings[] invalid =
        [
            // An earlier archive's OpenAi section is read and ignored, but it must still have the right shape.
            settings with
            {
                OpenAi = Legacy with { Provider = "other" },
            },
            settings with
            {
                OpenAi = Legacy with { PlatformModel = "" },
            },
            settings with
            {
                OpenAi = Legacy with { PlatformModel = new string('m', 129) },
            },
            settings with
            {
                Mail = settings.Mail with { TaskListId = null },
            },
            settings with
            {
                Mail = settings.Mail with { Zone = "" },
            },
            settings with
            {
                Mail = settings.Mail with { Topic = "projects/sample\nproject" },
            },
            settings with
            {
                Mail = settings.Mail with { Topic = new string('t', 303) },
            },
            settings with
            {
                Mail = settings.Mail with { Subscription = new string('s', 310) },
            },
        ];
        foreach (var value in invalid)
        {
            Reject(WithDigest(Sample() with { Settings = value }));
        }
        var empty = settings with
        {
            Mail = new BackupMailSettings(null, null, null, false, null, "UTC"),
            OpenAi = null,
        };
        Assert.Equal(empty, BackupArchive.Decode(WithDigest(Sample() with { Settings = empty })).Settings);
    }

    [Theory]
    [InlineData("gmail", "task_create", false)]
    [InlineData("gmail", "event_create", false)]
    [InlineData("web", "task_create", false)]
    [InlineData("api", "event_create", false)]
    [InlineData("web", "question_create", false)]
    [InlineData("api", "question_create", false)]
    [InlineData("web", "tag_update", true)]
    [InlineData("api", "tag_delete", true)]
    [InlineData("api", "mail_send", true)]
    [InlineData("mcp", "mail_reply", true)]
    [InlineData("mcp", "mail_forward", true)]
    [InlineData("mcp", "mail_draft_create", true)]
    [InlineData("mcp", "mail_draft_update", true)]
    [InlineData("mcp", "mail_draft_delete", true)]
    [InlineData("mcp", "mail_draft_send", true)]
    [InlineData("mcp", "mail_label_create", true)]
    [InlineData("mcp", "mail_label_update", true)]
    [InlineData("mcp", "mail_label_delete", true)]
    [InlineData("mcp", "mail_modify", true)]
    [InlineData("mcp", "mail_trash", true)]
    public void EveryRecordedActivitySurvivesTheArchive(string source, string action, bool changed)
    {
        var data = Sample();
        var row = data.Activity[1];
        row.Source = source;
        row.Action = action;
        row.Status = "succeeded";
        row.FinishedUtc = NowUtc;
        row.Target = "list=sample-list task=sample-task";
        row.ChangesJson = changed ? ActivityChanges.Encode([new("Subject", null, "Example")]) : null;
        var bytes = BackupArchive.Encode(data);
        var copy = BackupArchive.Decode(bytes);
        var restored = copy.Activity[1];
        Assert.Equal(
            (source, action, row.ChangesJson),
            (restored.Source, restored.Action, restored.ChangesJson)
        );
        Assert.Equal(bytes, BackupArchive.Encode(copy));
    }

    [Fact]
    public void BrowserEntriesStillNeedChangesUnlessTheyLinkACreation()
    {
        var data = Sample();
        var row = data.Activity[1];
        row.Source = "web";
        row.Action = "task_update";
        row.Status = "succeeded";
        row.FinishedUtc = NowUtc;
        Reject(WithDigest(data));
        row.Action = "task_create";
        row.ChangesJson = ActivityChanges.Encode([new("Title", null, "Example")]);
        Reject(WithDigest(data));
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
            json.Replace("\"version\":4", "\"version\":5"),
            json.Replace("\"activity\":[", "\"runs\":[],\"activity\":["),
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
        var snapshot = new BackupSnapshot(NowUtc, [], questions, [], []);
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

    private static byte[] WithDigest(BackupSnapshot data) => Envelope(4, data);

    private static byte[] Envelope<T>(int version, T data)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(data, ArchiveJson.File);
        var sha256 = Convert.ToHexString(SHA256.HashData(payload));
        return JsonSerializer.SerializeToUtf8Bytes(
            new
            {
                format = "daybyday",
                version,
                sha256,
                data,
            },
            ArchiveJson.File
        );
    }

    private static BackupSnapshot Sample()
    {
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
        var settings = new BackupSettings(
            new BackupMailSettings(
                "projects/sample-project/topics/daybyday-mail",
                "projects/sample-project/subscriptions/daybyday-mail",
                "daybyday-push@sample-project.iam.gserviceaccount.com",
                true,
                "sample-list",
                "America/Vancouver"
            ),
            null
        );
        return new BackupSnapshot(NowUtc, [addition, call], [question], [tag], [link], settings);
    }
}
