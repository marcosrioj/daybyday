using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.SetReminder;

public sealed record SetReminderCommand(string ItemKind, string ItemId, MessageReminderRequestDto Request)
    : IRequest<bool>;
