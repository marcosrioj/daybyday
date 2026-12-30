using System.Diagnostics.CodeAnalysis;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Messages.Common.Persistence.Encryption;

// Phone numbers, email addresses, names, subjects, titles and texts are encrypted with the key of their user. None of these
// columns is ever plain. Every read and write of them goes through here.
// The words below are part of each encrypted value, so they stay as they are, also where they name an earlier module.
public static class MessageCipher
{
    private const string PhoneNumber = "sms.phone.number";
    private const string PhoneSender = "sms.phone.sender";
    private const string VerificationNumber = "sms.verification.number";
    private const string ParticipantName = "sms.participant.name";
    private const string ParticipantNumber = "sms.participant.number";
    private const string Title = "sms.conversation.title";
    private const string Body = "sms.message.body";
    private const string Proposal = "sms.message.proposal";
    private const string Recipient = "sms.dispatch.recipient";
    private const string Evidence = "sms.consent.evidence";
    private const string EmailHeader = "messages.email.header";
    private const string EmailReferences = "messages.email.references";
    private const string EmailSubject = "messages.email.subject";
    private const string EmailSender = "messages.email.sender";
    private const string EmailReplyTo = "messages.email.reply_to";
    private const string EmailTo = "messages.email.to";
    private const string EmailCc = "messages.email.cc";
    private const string EmailBcc = "messages.email.bcc";
    private const string EmailContent = "messages.email.content";
    private const string AttachmentName = "messages.attachment.name";

    public static string SealPhone(this UserKey key, Guid id, string number) =>
        key.Seal(number, id, PhoneNumber);

    public static string OpenPhone(this UserKey key, Guid id, string number) =>
        key.Open(number, id, PhoneNumber);

    public static string SealSender(this UserKey key, Guid id, string name) =>
        key.Seal(name, id, PhoneSender);

    public static string OpenSender(this UserKey key, Guid id, string name) =>
        key.Open(name, id, PhoneSender);

    public static string SealVerification(this UserKey key, Guid id, string number) =>
        key.Seal(number, id, VerificationNumber);

    public static string OpenVerification(this UserKey key, Guid id, string number) =>
        key.Open(number, id, VerificationNumber);

    public static string SealName(this UserKey key, Guid id, string name) =>
        key.Seal(name, id, ParticipantName);

    public static string OpenName(this UserKey key, Guid id, string name) =>
        key.Open(name, id, ParticipantName);

    public static string SealAddress(this UserKey key, Guid id, string address) =>
        key.Seal(address, id, ParticipantNumber);

    public static string OpenAddress(this UserKey key, Guid id, string address) =>
        key.Open(address, id, ParticipantNumber);

    public static string SealTitle(this UserKey key, Guid id, string title) => key.Seal(title, id, Title);

    public static string OpenTitle(this UserKey key, Guid id, string title) => key.Open(title, id, Title);

    public static string SealBody(this UserKey key, Guid id, string text) => key.Seal(text, id, Body);

    public static string OpenBody(this UserKey key, Guid id, string text) => key.Open(text, id, Body);

    public static string SealProposal(this UserKey key, Guid id, string change) =>
        key.Seal(change, id, Proposal);

    public static string OpenProposal(this UserKey key, Guid id, string change) =>
        key.Open(change, id, Proposal);

    public static string SealRecipient(this UserKey key, Guid id, string number) =>
        key.Seal(number, id, Recipient);

    public static string OpenRecipient(this UserKey key, Guid id, string number) =>
        key.Open(number, id, Recipient);

    [return: NotNullIfNotNull(nameof(text))]
    public static string? SealEvidence(this UserKey key, Guid id, string? text) =>
        key.Seal(text, id, Evidence);

    [return: NotNullIfNotNull(nameof(text))]
    public static string? OpenEvidence(this UserKey key, Guid id, string? text) =>
        key.Open(text, id, Evidence);

    public static string SealFile(this UserKey key, Guid id, string name) =>
        key.Seal(name, id, AttachmentName);

    public static string OpenFile(this UserKey key, Guid id, string name) =>
        key.Open(name, id, AttachmentName);

    // The key that opens the files of one email. A new key of the user changes this and leaves the files alone.
    public static string SealSecret(this UserKey key, Guid id, byte[] secret) =>
        key.Seal(Convert.ToBase64String(secret), id, EmailContent);

    public static byte[] OpenSecret(this UserKey key, Guid id, string secret) =>
        Convert.FromBase64String(key.Open(secret, id, EmailContent));

    // An email holds many private fields, so it is sealed and opened as a whole.
    public static void Seal(this UserKey key, EmailEntry row, EmailHeaders headers)
    {
        row.HeaderId = key.Seal(headers.Id, row.Id, EmailHeader);
        row.References = key.Seal(headers.References, row.Id, EmailReferences);
        row.Subject = key.Seal(headers.Subject, row.Id, EmailSubject);
        row.Sender = key.Seal(headers.Sender, row.Id, EmailSender);
        row.ReplyTo = key.Seal(Pack(headers.ReplyTo), row.Id, EmailReplyTo);
        row.To = key.Seal(Pack(headers.To), row.Id, EmailTo);
        row.Cc = key.Seal(Pack(headers.Cc), row.Id, EmailCc);
        row.Bcc = key.Seal(Pack(headers.Bcc), row.Id, EmailBcc);
    }

    public static EmailHeaders Open(this UserKey key, EmailEntry row) =>
        new(
            key.Open(row.HeaderId, row.Id, EmailHeader),
            key.Open(row.References, row.Id, EmailReferences),
            key.Open(row.Subject, row.Id, EmailSubject),
            key.Open(row.Sender, row.Id, EmailSender),
            Unpack(key.Open(row.ReplyTo, row.Id, EmailReplyTo)),
            Unpack(key.Open(row.To, row.Id, EmailTo)),
            Unpack(key.Open(row.Cc, row.Id, EmailCc)),
            Unpack(key.Open(row.Bcc, row.Id, EmailBcc))
        );

    // One address in a line. A line break cannot be part of an address.
    private static string Pack(string[] addresses) => string.Join('\n', addresses);

    private static string[] Unpack(string addresses) =>
        addresses.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    // Whole rows, for a new key of the user.
    public static void Rekey(this PhoneEntry row, UserKey current, UserKey next)
    {
        row.Number = next.SealPhone(row.Id, current.OpenPhone(row.Id, row.Number));
        row.SenderName = next.SealSender(row.Id, current.OpenSender(row.Id, row.SenderName));
    }

    public static void Rekey(this VerificationEntry row, UserKey current, UserKey next) =>
        row.Number = next.SealVerification(row.Id, current.OpenVerification(row.Id, row.Number));

    public static void Rekey(this ParticipantEntry row, UserKey current, UserKey next)
    {
        row.Name = next.SealName(row.Id, current.OpenName(row.Id, row.Name));
        row.Address = next.SealAddress(row.Id, current.OpenAddress(row.Id, row.Address));
    }

    public static void Rekey(this ConversationEntry row, UserKey current, UserKey next) =>
        row.Title = next.SealTitle(row.Id, current.OpenTitle(row.Id, row.Title));

    public static void Rekey(this MessageEntry row, UserKey current, UserKey next)
    {
        row.Body = next.SealBody(row.Id, current.OpenBody(row.Id, row.Body));
        if (row.Proposal != null)
        {
            row.Proposal = next.SealProposal(row.Id, current.OpenProposal(row.Id, row.Proposal));
        }
    }

    public static void Rekey(this DispatchEntry row, UserKey current, UserKey next) =>
        row.Recipient = next.SealRecipient(row.Id, current.OpenRecipient(row.Id, row.Recipient));

    public static void Rekey(this ConsentEntry row, UserKey current, UserKey next) =>
        row.Evidence = next.SealEvidence(row.Id, current.OpenEvidence(row.Id, row.Evidence));

    public static void Rekey(this EmailEntry row, UserKey current, UserKey next)
    {
        next.Seal(row, current.Open(row));
        if (row.ContentSecret != null)
        {
            row.ContentSecret = next.SealSecret(row.Id, current.OpenSecret(row.Id, row.ContentSecret));
        }
    }

    public static void Rekey(this AttachmentEntry row, UserKey current, UserKey next) =>
        row.Name = next.SealFile(row.Id, current.OpenFile(row.Id, row.Name));
}
