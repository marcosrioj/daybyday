using System.Globalization;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages;

internal sealed record FakeFile(string Name, string Type, byte[] Content)
{
    public static FakeFile Of(string name, string text, string type = "text/plain") =>
        new(name, type, Encoding.UTF8.GetBytes(text));
}

// A message in a mailbox, as the service keeps it.
internal sealed class FakeMail
{
    public string Id { get; set; } = "";
    public string ThreadId { get; set; } = "";

    // In the order in which they were given.
    public List<string> Labels { get; } = [];
    public List<(string Name, string Value)> Headers { get; init; } = [];
    public string Text { get; init; } = "";
    public string? Html { get; init; }
    public FakeFile[] Files { get; init; } = [];
    public DateTimeOffset Time { get; set; }

    public string? Header(string name) =>
        Headers
            .Where(header => header.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            .Select(header => header.Value)
            .FirstOrDefault();

    public string From => Header("From") ?? "";
    public string Subject => Header("Subject") ?? "";
    public string[] To => List("To");
    public string[] Cc => List("Cc");
    public string[] Bcc => List("Bcc");
    public string Snippet => Text.Length <= 100 ? Text : Text[..100];
    public string Arrived => Time.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);

    private string[] List(string name) =>
        Header(name)?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        ?? [];
}

internal sealed class FakeLabel(string id, string name, bool system)
{
    public string Id => id;
    public bool System => system;
    public string Name { get; set; } = name;
    public string? InList { get; set; }
    public string? InMessages { get; set; }
    public (string Text, string Background)? Color { get; set; }
}

// One line of the record of changes. Kind is the name of its field. Labels are the ones that a change added or took away, and
// Present are those that the message had by then.
internal sealed record FakeChange(
    ulong Id,
    string Kind,
    string Message,
    string Thread,
    string[]? Labels,
    string[] Present
);

// One mailbox of the fake Gmail, and what other programs and people do with it. The IDs of its messages begin anew in every
// mailbox, so two of them hold different messages with the same ID.
internal sealed class FakeMailbox(string address, Func<DateTimeOffset> now)
{
    public const string Added = "messagesAdded";
    public const string Deleted = "messagesDeleted";
    public const string LabelsAdded = "labelsAdded";
    public const string LabelsRemoved = "labelsRemoved";

    private static readonly string[] System =
    [
        "INBOX",
        "SENT",
        "DRAFT",
        "SPAM",
        "TRASH",
        "UNREAD",
        "STARRED",
        "IMPORTANT",
        "CATEGORY_PROMOTIONS",
        "CATEGORY_SOCIAL",
        "CATEGORY_UPDATES",
        "CATEGORY_FORUMS",
    ];

    // The files of a message have another ID with every read, and the earlier ones still work.
    private readonly Dictionary<string, byte[]> files = [];
    private readonly List<FakeMail> mails = [];
    private int message;
    private int draft;
    private int label;
    private int file;

    public string Address => address;
    public string Token { get; } = Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes("token of " + address));
    public DateTimeOffset Now => now();

    // The user took the access away at the service, so every call answers 401.
    public bool Revoked { get; set; }

    // The last change, and the one before the first that the service still knows.
    public ulong Record { get; private set; } = 1_000;
    public ulong Forgotten { get; private set; }
    public List<FakeChange> Changes { get; } = [];

    // So many pages of the record hold nothing before the first one that does, and whether a page is only known for a moment.
    public int EmptyPages { get; set; }
    public bool ForgetsPages { get; set; }
    public string? Topic { get; set; }
    public DateTimeOffset? WatchedUntil { get; set; }

    public IReadOnlyList<FakeMail> Mails => mails;
    public Dictionary<string, string> Drafts { get; } = [];
    public List<FakeLabel> Labels { get; } = [.. System.Select(name => new FakeLabel(name, name, true))];

    public FakeMail[] Sent => [.. mails.Where(mail => mail.Labels.Contains("SENT"))];
    public FakeMail[] Waiting => [.. Drafts.Values.Select(Get)];

    public FakeMail? Find(string id) => mails.SingleOrDefault(mail => mail.Id == id);

    public FakeMail Get(string id) => Find(id) ?? throw new KeyNotFoundException(id);

    public FakeMail[] Thread(string id) => [.. mails.Where(mail => mail.ThreadId == id)];

    // ---- what other people and programs do ----

    // Somebody writes to the mailbox. Answers names the message that they reply to, which puts theirs in its conversation.
    public FakeMail Receives(
        string from,
        string subject,
        string text,
        FakeMail? answers = null,
        bool verified = true,
        string? html = null,
        string? to = null,
        string? cc = null,
        string[]? labels = null,
        FakeFile[]? files = null,
        params (string Name, string Value)[] headers
    )
    {
        var mail = new FakeMail
        {
            Text = text,
            Html = html,
            Files = files ?? [],
        };
        if (verified)
        {
            var domain = from.TrimEnd('>')[(from.LastIndexOf('@') + 1)..].TrimEnd('>');
            mail.Headers.Add(
                (
                    "Authentication-Results",
                    $"mx.google.com; dkim=pass header.i=@{domain} header.s=x; dmarc=pass (p=NONE) header.from={domain}"
                )
            );
        }
        mail.Headers.AddRange([("From", from), ("To", to ?? address), ("Subject", subject)]);
        if (cc != null)
        {
            mail.Headers.Add(("Cc", cc));
        }
        Answer(mail, answers);
        // A header that the test names takes the place of the usual one.
        mail.Headers.RemoveAll(header => headers.Any(own => own.Name == header.Name));
        mail.Headers.AddRange(headers);
        return Add(mail, answers?.ThreadId, labels ?? ["UNREAD", "INBOX"]);
    }

    // The user writes with another program, or with the web page of the service.
    public FakeMail Writes(string to, string subject, string text, FakeMail? answers = null)
    {
        var mail = new FakeMail { Text = text };
        mail.Headers.AddRange([("From", address), ("To", to), ("Subject", subject)]);
        Answer(mail, answers);
        return Add(mail, answers?.ThreadId, ["SENT"]);
    }

    private static void Answer(FakeMail mail, FakeMail? parent)
    {
        if (parent?.Header("Message-ID") is not { } id)
        {
            return;
        }
        mail.Headers.Add(("In-Reply-To", id));
        mail.Headers.Add(("References", $"{parent.Header("References")} {id}".Trim()));
    }

    // The message is gone for good, also from Trash.
    public void Delete(FakeMail mail)
    {
        mails.Remove(mail);
        Note(Deleted, mail, null);
    }

    public void Change(FakeMail mail, string[] add, string[] remove)
    {
        var added = add.Except(mail.Labels).ToArray();
        var removed = remove.Intersect(mail.Labels).ToArray();
        mail.Labels.AddRange(added);
        mail.Labels.RemoveAll(removed.Contains);
        if (added.Length > 0)
        {
            Note(LabelsAdded, mail, added);
        }
        if (removed.Length > 0)
        {
            Note(LabelsRemoved, mail, removed);
        }
    }

    // The service keeps its record of changes for about a week.
    public void ForgetHistory()
    {
        Record++;
        Forgotten = Record;
        Changes.Clear();
    }

    // ---- what DayByDay asks for ----

    public FakeMail Send(FakeMail mail, string? thread)
    {
        mail.Headers.RemoveAll(header => header.Name == "Message-ID");
        return Add(mail, thread, mail.To.Contains(address) ? ["SENT", "UNREAD", "INBOX"] : ["SENT"]);
    }

    public string AddDraft(FakeMail mail, string? thread)
    {
        Add(mail, thread, ["DRAFT"]);
        var id = $"r-{++draft}";
        Drafts[id] = mail.Id;
        return id;
    }

    // Every change of a draft is another message in the same conversation.
    public string ChangeDraft(string id, FakeMail mail, string? thread)
    {
        var before = Get(Drafts[id]);
        Delete(before);
        Add(mail, thread ?? before.ThreadId, ["DRAFT"]);
        Drafts[id] = mail.Id;
        return id;
    }

    public FakeMail SendDraft(string id)
    {
        var before = Get(Drafts[id]);
        Drafts.Remove(id);
        Delete(before);
        var mail = new FakeMail
        {
            Headers = before.Headers,
            Text = before.Text,
            Html = before.Html,
            Files = before.Files,
        };
        return Send(mail, before.ThreadId);
    }

    public void DeleteDraft(string id)
    {
        var mail = Get(Drafts[id]);
        Drafts.Remove(id);
        Delete(mail);
    }

    public FakeLabel AddLabel(string name)
    {
        var added = new FakeLabel($"Label_{++label}", name, false);
        Labels.Add(added);
        return added;
    }

    public void RemoveLabel(FakeLabel item)
    {
        Labels.Remove(item);
        foreach (var mail in mails.Where(mail => mail.Labels.Contains(item.Id)).ToArray())
        {
            Change(mail, [], [item.Id]);
        }
    }

    private FakeMail Add(FakeMail mail, string? thread, string[] labels)
    {
        mail.Id = (0x18c0_0000_0000_0000UL + (ulong)++message).ToString("x", CultureInfo.InvariantCulture);
        mail.ThreadId = thread ?? mail.Id;
        mail.Time = now();
        mail.Labels.AddRange(labels);
        if (mail.Header("Message-ID") == null)
        {
            mail.Headers.Add(("Message-ID", $"<{mail.Id}.{address.Split('@')[0]}@mail.example.test>"));
        }
        mails.Add(mail);
        Note(Added, mail, null);
        return mail;
    }

    private void Note(string kind, FakeMail mail, string[]? labels) =>
        Changes.Add(new(++Record, kind, mail.Id, mail.ThreadId, labels, [.. mail.Labels]));

    // The newest first. Only the few operators that DayByDay uses are understood.
    public FakeMail[] Search(string query, string[] labels, bool spamTrash)
    {
        IEnumerable<FakeMail> found = mails
            .OrderByDescending(mail => mail.Time)
            .ThenByDescending(mail => mail.Id);
        if (!spamTrash)
        {
            found = found.Where(mail => !mail.Labels.Contains("SPAM") && !mail.Labels.Contains("TRASH"));
        }
        found = found.Where(mail => labels.All(mail.Labels.Contains));
        foreach (var word in query.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            found = word.Split(':', 2) switch
            {
                ["after", var time] => found.Where(mail => mail.Time.ToUnixTimeSeconds() >= Number(time)),
                ["before", var time] => found.Where(mail => mail.Time.ToUnixTimeSeconds() < Number(time)),
                ["is", "unread"] => found.Where(mail => mail.Labels.Contains("UNREAD")),
                ["is", "starred"] => found.Where(mail => mail.Labels.Contains("STARRED")),
                ["-in", "sent"] => found.Where(mail => !mail.Labels.Contains("SENT")),
                ["-in", "drafts"] => found.Where(mail => !mail.Labels.Contains("DRAFT")),
                ["in", "inbox"] => found.Where(mail => mail.Labels.Contains("INBOX")),
                ["from", var name] => found.Where(mail => Has(mail.From, name)),
                [var plain] => found.Where(mail =>
                    Has(mail.From, plain) || Has(mail.Subject, plain) || Has(mail.Text, plain)
                ),
                _ => throw new NotSupportedException($"The fake mailbox does not know {word}."),
            };
        }
        return [.. found];
    }

    private static bool Has(string text, string word) =>
        text.Contains(word, StringComparison.OrdinalIgnoreCase);

    private static long Number(string text) => long.Parse(text, CultureInfo.InvariantCulture);

    // ---- how a message looks to a program ----

    public byte[] Content(FakeMail mail, string id) =>
        files.TryGetValue($"{mail.Id} {id}", out var content) ? content : throw new KeyNotFoundException(id);

    public object Payload(FakeMail mail)
    {
        var headers = mail
            .Headers.Select(header => new { name = header.Name, value = header.Value })
            .ToArray();
        if (mail.Files.Length == 0)
        {
            return Words(mail, "", headers);
        }
        return new
        {
            partId = "",
            mimeType = "multipart/mixed",
            filename = "",
            headers,
            body = new { size = 0 },
            parts = mail
                .Files.Select(
                    (item, index) =>
                        (object)
                            new
                            {
                                partId = $"{index + 1}",
                                mimeType = item.Type,
                                filename = item.Name,
                                headers = Array.Empty<object>(),
                                body = new
                                {
                                    attachmentId = Reachable(mail, item),
                                    size = item.Content.Length,
                                },
                            }
                )
                .Prepend(Words(mail, "0", [])),
        };
    }

    private string Reachable(FakeMail mail, FakeFile item)
    {
        var id = $"file-{++file}";
        files[$"{mail.Id} {id}"] = item.Content;
        return id;
    }

    private static object Words(FakeMail mail, string part, object[] headers)
    {
        if (mail.Html == null)
        {
            return Body(part, "text/plain", mail.Text, headers);
        }
        return mail.Text.Length == 0
            ? Body(part, "text/html", mail.Html, headers)
            : new
            {
                partId = part,
                mimeType = "multipart/alternative",
                filename = "",
                headers,
                body = new { size = 0 },
                parts = new[]
                {
                    Body($"{part}.0".Trim('.'), "text/plain", mail.Text, []),
                    Body($"{part}.1".Trim('.'), "text/html", mail.Html, []),
                },
            };
    }

    private static object Body(string part, string type, string text, object[] headers)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return new
        {
            partId = part,
            mimeType = type,
            filename = "",
            headers,
            body = new { size = bytes.Length, data = Base64UrlEncoder.Encode(bytes) },
        };
    }
}
