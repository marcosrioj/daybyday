using System.Globalization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages;

// The service behind Postbox. Its mailboxes give the same IDs as those of the fake Gmail, which must never matter.
internal sealed class PostboxServer(Func<DateTimeOffset> now)
{
    private readonly Lock gate = new();
    private readonly List<FakeMailbox> mailboxes = [];
    private readonly List<string> calls = [];

    // What DayByDay asked for, oldest first.
    public string[] Calls
    {
        get
        {
            lock (gate)
            {
                return [.. calls];
            }
        }
    }

    public FakeMailbox Mailbox(string address)
    {
        lock (gate)
        {
            if (mailboxes.Find(item => item.Address == address) is { } found)
            {
                return found;
            }
            var mailbox = new FakeMailbox(address, now);
            mailboxes.Add(mailbox);
            return mailbox;
        }
    }

    // One call of a program that holds the token of a mailbox.
    public T Call<T>(string token, string call, Func<FakeMailbox, T> answer)
    {
        lock (gate)
        {
            calls.Add(call);
            var mailbox = mailboxes.Find(item => item.Token == token && !item.Revoked)
                ?? throw new ApiErrorException("provider_reconnect", 503);
            return answer(mailbox);
        }
    }
}

// Another mail service, with fewer abilities than Gmail: it reads, says what changed and sends. It keeps no drafts, has no
// labels that a user makes, moves nothing and reports nothing by itself, and so its class says nothing about these. This
// class and its registration are everything that another service needs.
internal sealed class Postbox(PostboxServer server) : IEmailReader, IEmailFeed, IEmailSender
{
    public const string ProviderId = "postbox";

    // The addresses that belong to it in the tests.
    public const string Domain = "@postbox.example.test";

    public static void Add(IServiceCollection services) => services.AddScoped<IEmailProvider, Postbox>();

    public string Id => ProviderId;

    public string Source => "postbox";

    // It has no web page.
    public string? WebLink(string email, string threadId) => null;

    // ---- reading ----

    public Task<EmailIdPage> List(
        string token,
        string? query,
        string[] labels,
        bool spamTrash,
        string? page,
        int limit,
        CancellationToken ct
    ) => Call(token, "list", mailbox =>
        {
            var found = mailbox.Search(query ?? "", labels, spamTrash);
            var start = page == null ? 0 : int.Parse(page, CultureInfo.InvariantCulture);
            return new EmailIdPage(
                [.. found.Skip(start).Take(limit).Select(mail => mail.Id)],
                start + limit < found.Length ? $"{start + limit}" : null,
                found.Length
            );
        });

    public Task<EmailItem> Get(string token, string id, CancellationToken ct) =>
        Call(token, $"get {id}", mailbox => Shown(Found(mailbox, id)));

    public Task<EmailItem> Metadata(string token, string id, CancellationToken ct) =>
        Call(token, $"head {id}", mailbox => Shown(Found(mailbox, id)));

    public Task<EmailItem[]> MetadataMany(string token, string[] ids, CancellationToken ct) =>
        Call(token, "heads", mailbox => ids.Select(mailbox.Find).OfType<FakeMail>().Select(Shown).ToArray());

    public Task<EmailConversation> GetThread(string token, string id, bool full, CancellationToken ct) =>
        Call(token, $"thread {id}", mailbox =>
            mailbox.Thread(id) is { Length: > 0 } mails
                ? new EmailConversation(id, [.. mails.Select(Shown)])
                : throw Missing()
        );

    public Task<byte[]> Attachment(string token, string message, string attachment, CancellationToken ct) =>
        Call(token, $"file {attachment}", mailbox =>
            Found(mailbox, message)
                .Files[int.Parse(attachment.Split('-')[1], CultureInfo.InvariantCulture)]
                .Content
        );

    // It understands a few words and no operators of Gmail that DayByDay does not use.
    public string Query(EmailFilter filter) =>
        string.Join(
            ' ',
            new[]
            {
                filter.Text ?? "",
                filter.Unread ? "is:unread" : "",
                filter.Received ? "-in:sent -in:drafts" : "",
                filter.Inbox ? "in:inbox" : "",
                filter.Since is { } since ? $"after:{since.ToUnixTimeSeconds()}" : "",
                filter.Before is { } before ? $"before:{before.ToUnixTimeSeconds()}" : "",
            }.Where(part => part.Length > 0)
        );

    public bool Verified(EmailItem message) =>
        EmailMime.Find(message.Payload, "Authentication-Results") != null;

    // ---- what changed ----

    public Task<string> Latest(string token, CancellationToken ct) =>
        Call(token, "latest", mailbox => $"change {mailbox.Record}");

    public Task<EmailChanges?> Changes(string token, string position, CancellationToken ct) =>
        Call(token, "changes", mailbox =>
        {
            var start = ulong.Parse(position.Split(' ')[1], CultureInfo.InvariantCulture);
            return start < mailbox.Forgotten
                ? null
                : new EmailChanges(
                    [
                        .. mailbox
                            .Changes.Where(change => change.Id > start)
                            .Select(change => new EmailChange(
                                change.Kind switch
                                {
                                    FakeMailbox.Added => EmailChange.Arrived,
                                    FakeMailbox.LabelsAdded => EmailChange.Labelled,
                                    FakeMailbox.LabelsRemoved => EmailChange.Unlabelled,
                                    _ => EmailChange.Gone,
                                },
                                change.Message,
                                change.Labels ?? (change.Kind == FakeMailbox.Added ? change.Present : [])
                            )),
                    ],
                    $"change {mailbox.Record}",
                    More: false
                );
        });

    // ---- sending ----

    public Task<EmailSent> Send(
        string token,
        byte[] message,
        CancellationToken ct,
        string? threadId = null
    ) => Call(token, "send", mailbox =>
        {
            var mail = mailbox.Send(FakeMime.Read(message), threadId);
            return new EmailSent(mail.Id, mail.ThreadId);
        });

    public Task<EmailItem?> FindSent(
        string token,
        string reference,
        DateTimeOffset since,
        CancellationToken ct
    ) =>
        Call(token, "find sent", mailbox =>
            mailbox.Sent.FirstOrDefault(mail => mail.Header(EmailMime.Reference) == reference) is { } mail
                ? Shown(mail)
                : null
        );

    // ---- how it says it ----

    private Task<T> Call<T>(string token, string call, Func<FakeMailbox, T> answer) =>
        Task.FromResult(server.Call(token, call, answer));

    private static FakeMail Found(FakeMailbox mailbox, string id) => mailbox.Find(id) ?? throw Missing();

    private static ApiErrorException Missing() => new("email_missing", 404);

    private static EmailItem Shown(FakeMail mail) =>
        new(mail.Id, mail.ThreadId, [.. mail.Labels], mail.Snippet, mail.Arrived, Payload(mail));

    private static EmailPart Payload(FakeMail mail)
    {
        EmailHeader[] headers =
        [
            .. mail.Headers.Select(header => new EmailHeader(header.Name, header.Value)),
        ];
        return mail.Files.Length == 0
            ? Words(mail, "", headers)
            : new(
                "multipart/mixed",
                "",
                headers,
                null,
                [
                    Words(mail, "0", []),
                    .. mail.Files.Select(
                        (file, index) =>
                            new EmailPart(
                                file.Type,
                                file.Name,
                                [],
                                new(null, $"{mail.Id}-{index}", file.Content.Length),
                                null,
                                $"{index + 1}"
                            )
                    ),
                ]
            );
    }

    private static EmailPart Words(FakeMail mail, string part, EmailHeader[] headers) =>
        new(
            "text/plain",
            "",
            headers,
            new(Base64UrlEncoder.Encode(mail.Text), null, mail.Text.Length),
            null,
            part
        );
}
