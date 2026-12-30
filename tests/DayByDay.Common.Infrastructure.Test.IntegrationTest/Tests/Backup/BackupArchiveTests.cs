using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Memory.Common.Persistence.Entities;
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
            [new("google", "account-1")],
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
                new AttachmentBackup(
                    Guid.NewGuid(),
                    "task",
                    parent.Id,
                    "notes.txt",
                    "text/plain",
                    Convert.ToHexStringLower(SHA256.HashData(bytes)),
                    bytes,
                    NowUtc
                ),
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
        Assert.Equal(2, copy.Planning.Tasks.Length);
        Assert.Equal(bytes, Assert.Single(copy.Planning.Attachments).Content);
        Assert.Equal(step.Id, Assert.Single(copy.QuestionVersions).Id);
        Assert.Equal(
            ("google", "account-1"),
            (copy.Planning.Accounts[0].Provider, copy.Planning.Accounts[0].Account)
        );

        // No row names its user, so the archive opens for the same person on another installation.
        var text = Encoding.UTF8.GetString(BackupArchive.Encode(snapshot));
        Assert.DoesNotContain("userId", text);
        Assert.DoesNotContain(user.ToString(), text);

        // A task in a missing list, a missing parent, a changed attachment, an unknown state and a provider listed twice
        // are not restorable.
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
                    Planning = planning with
                    {
                        Attachments = [planning.Attachments[0] with { Content = "other"u8.ToArray() }],
                    },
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
        Reject(
            WithDigest(
                snapshot with
                {
                    Planning = planning with { Accounts = [planning.Accounts[0], planning.Accounts[0]] },
                }
            )
        );
    }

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
    public void SettingsSurviveTheArchiveWithoutCredentials()
    {
        var snapshot = Sample();
        var bytes = BackupArchive.Encode(snapshot);
        var copy = BackupArchive.Decode(bytes);
        Assert.Equal(snapshot.Settings, copy.Settings);
        Assert.Equal(bytes, BackupArchive.Encode(copy));
        var settings = JsonElement.Parse(bytes).GetProperty("data").GetProperty("settings");
        Assert.Equal(["mail"], settings.EnumerateObject().Select(property => property.Name).ToArray());
        Assert.Equal(
            ["triageEnabled", "taskListId", "zone"],
            settings.GetProperty("mail").EnumerateObject().Select(property => property.Name).ToArray()
        );
        var json = Encoding.UTF8.GetString(bytes);
        Reject(Encoding.UTF8.GetBytes(json.Replace("\"zone\":", "\"key\":\"sk-fixture\",\"zone\":")));
        // Any edit to the settings breaks the digest.
        Reject(Encoding.UTF8.GetBytes(json.Replace("sample-list", "other-list")));
    }

    [Fact]
    public void RejectsMalformedSettingsWithARecomputedDigest()
    {
        var settings = Sample().Settings!;
        BackupSettings[] invalid =
        [
            settings with
            {
                Mail = settings.Mail! with { TaskListId = null },
            },
            settings with
            {
                Mail = settings.Mail! with { Zone = "" },
            },
            settings with
            {
                Mail = settings.Mail! with { TaskListId = "sample\nlist" },
            },
            settings with
            {
                Mail = settings.Mail! with { TaskListId = new string('t', 513) },
            },
            settings with
            {
                Mail = settings.Mail! with { Zone = new string('z', 101) },
            },
            settings with
            {
                Assistants = new(new string('r', 601), 30),
            },
            settings with
            {
                Assistants = new("A null \0 character", 30),
            },
            settings with
            {
                Assistants = new("", -1),
            },
            settings with
            {
                Assistants = new("", 367),
            },
        ];
        foreach (var value in invalid)
        {
            Reject(WithDigest(Sample() with { Settings = value }));
        }
        var empty = new BackupSettings(new BackupMailSettings(false, null, "UTC"));
        Assert.Equal(empty, BackupArchive.Decode(WithDigest(Sample() with { Settings = empty })).Settings);
    }

    // The digest covers the data as it is written again after reading, so a field that an older file does not have must
    // stay out of it.
    [Fact]
    public void AFileFromBeforeTheRulesForAssistantsStillOpensAndANewOneKeepsThem()
    {
        var older = BackupArchive.Encode(Sample());
        Assert.DoesNotContain("\"assistants\"", Encoding.UTF8.GetString(older));
        var opened = BackupArchive.Decode(older);
        Assert.Null(opened.Settings!.Assistants);
        Assert.Equal(older, BackupArchive.Encode(opened));

        var rules = new BackupAssistantSettings("Answer in French.\nKeep health out.", 0);
        var data = Sample();
        var newer = BackupArchive.Encode(data with { Settings = data.Settings! with { Assistants = rules } });
        Assert.Equal(rules, BackupArchive.Decode(newer).Settings!.Assistants);
    }

    [Theory]
    // Entries from before a creation said what it recorded.
    [InlineData("mail", "task_create", false)]
    [InlineData("mail", "event_create", false)]
    [InlineData("mail", "task_create", true)]
    [InlineData("mail", "event_create", true)]
    [InlineData("web", "question_create", true)]
    [InlineData("web", "task_list_create", true)]
    // Actions that a backup once refused, so a person who had renamed a list or added a file could not make one.
    [InlineData("web", "task_list_rename", true)]
    [InlineData("web", "task_list_delete", true)]
    [InlineData("web", "task_items_update", true)]
    [InlineData("web", "attachment_add", true)]
    [InlineData("web", "attachment_delete", true)]
    [InlineData("web", "undo_last", true)]
    [InlineData("web", "task_repeat", true)]
    [InlineData("mcp", "task_repeat", true)]
    [InlineData("mcp", "task_update", true)]
    [InlineData("web", "variable_set", true)]
    [InlineData("web", "variable_reset", true)]
    [InlineData("web", "storage_sweep", true)]
    [InlineData("web", "user_role", true)]
    [InlineData("web", "mcp_settings_update", true)]
    [InlineData("mcp", "events_batch_delete", true)]
    [InlineData("web", "task_create", false)]
    [InlineData("web", "event_create", false)]
    [InlineData("web", "question_create", false)]
    [InlineData("web", "tag_update", true)]
    [InlineData("web", "tag_delete", true)]
    [InlineData("web", "mail_send", true)]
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
    public void TheAssistantNameSurvivesTheArchiveAndIsLeftOutWhenUnknown()
    {
        var data = Sample();
        // A file from before the name was kept has no such field, and its checksum must still match.
        var older = BackupArchive.Encode(data);
        Assert.DoesNotContain("\"agent\"", Encoding.UTF8.GetString(older));
        Assert.Null(BackupArchive.Decode(older).Activity[1].Agent);

        var row = data.Activity[1];
        row.Source = "mcp";
        row.Agent = "Muse";
        Assert.Equal("Muse", BackupArchive.Decode(BackupArchive.Encode(data)).Activity[1].Agent);
        row.Agent = new string('m', 81);
        Reject(WithDigest(data));
        row.Agent = "Muse";
        row.Source = "mail";
        Reject(WithDigest(data));
    }

    [Fact]
    public void BrowserEntriesNeedChangesUnlessTheyLinkACreation()
    {
        var data = Sample();
        var row = data.Activity[1];
        row.Source = "web";
        row.Action = "task_update";
        row.Status = "succeeded";
        row.FinishedUtc = NowUtc;
        Reject(WithDigest(data));
        row.Action = "task_create";
        Assert.Null(BackupArchive.Decode(BackupArchive.Encode(data)).Activity[1].ChangesJson);
    }

    [Theory]
    [InlineData("web", "question_update")]
    [InlineData("web", "task_completion")]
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
            json.Replace("\"version\":1,\"sha256\"", "\"version\":2,\"sha256\""),
            json.Replace("\"activity\":[", "\"runs\":[],\"activity\":["),
            json.Replace("\"work\"", "\"home\""),
            json.Replace("\"data\":", "\"data\":{},\"data\":"),
            json.Replace("\"questions\":[", "\"questions\":[null,"),
            json.Replace("\"position\":0", "\"position\":0,\"position\":0"),
            json.Replace("\"position\":0", "\"position\":0,\"tag\":null"),
            json.Replace(",\"position\":0", ""),
            json.Replace("\"position\":0", "\"position\":\"0\""),
            json.Replace("\"source\":\"mcp\"", "\"source\":null"),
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
        var snapshot = Backups.Empty(NowUtc) with { Questions = questions };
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
            Source = "mcp",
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
        return Backups.Empty(NowUtc) with
        {
            Activity = [addition, call],
            Questions = [question],
            Tags = [tag],
            QuestionTags = [link],
            Settings = new BackupSettings(new BackupMailSettings(true, "sample-list", "America/Vancouver")),
        };
    }
}
