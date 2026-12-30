using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.PurgeMessages;

// Deletes what the current user no longer needs to keep.
internal sealed record PurgeMessagesCommand : IRequest<bool>;
