namespace DayByDay.Models.Messages.Dtos.Conversation;

// What only an email has. Every header is as the sender wrote it and untrusted. Nature says who or what wrote it: person,
// automatic, list, calendar, away or bounce. Verified says that the provider checked the domain of the sender. Kept is false
// when only what became of the message is known here, and then its content is read from the mailbox. Seen to Missing are how
// the message was in the mailbox when that was last seen, and reading it here changes none of them. Quoted is the part of
// the text that somebody wrote before. The Remote IDs are those of the mailbox.
public sealed record MessageEmailDto(
    string Subject,
    string From,
    string[] ReplyTo,
    string[] To,
    string[] Cc,
    string[] Bcc,
    string Nature,
    bool Verified,
    bool Kept,
    bool Shortened,
    bool Seen,
    bool Starred,
    bool Inbox,
    bool Spam,
    bool Trashed,
    bool Missing,
    string Quoted,
    MessageFileDto[] Files,
    string? RemoteId,
    string? RemoteThreadId,
    string? RemoteDraftId,
    string? Link
);
