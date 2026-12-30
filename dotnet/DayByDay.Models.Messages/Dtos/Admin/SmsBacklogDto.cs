namespace DayByDay.Models.Messages.Dtos.Admin;

// Work that waits: messages to send, messages that arrived, and messages whose result is uncertain.
public sealed record SmsBacklogDto(int Queued, int Received, int Uncertain, DateTimeOffset? OldestUtc);
