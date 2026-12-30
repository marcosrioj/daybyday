namespace DayByDay.Models.Messages.Dtos.Conversation;

// The account that a message goes through. Id is the phone or the mailbox of the user. Provider is the service behind it.
// Label is the address, or the last digits of the phone. Sender is what the other people see: the address, or the service
// number, which is empty while the user has none.
public sealed record MessageAccountDto(Guid Id, string Channel, string Provider, string Label, string Sender);
