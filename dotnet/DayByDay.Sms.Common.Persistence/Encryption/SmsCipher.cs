using System.Diagnostics.CodeAnalysis;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Common.Persistence.Entities;

namespace DayByDay.Sms.Common.Persistence.Encryption;

// Phone numbers, names, titles and texts are encrypted with the key of their user. Text messages need that key, so none of
// these columns is ever plain. Every read and write of them goes through here.
public static class SmsCipher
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

    public static string SealNumber(this UserKey key, Guid id, string number) =>
        key.Seal(number, id, ParticipantNumber);

    public static string OpenNumber(this UserKey key, Guid id, string number) =>
        key.Open(number, id, ParticipantNumber);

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
        row.Number = next.SealNumber(row.Id, current.OpenNumber(row.Id, row.Number));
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
}
