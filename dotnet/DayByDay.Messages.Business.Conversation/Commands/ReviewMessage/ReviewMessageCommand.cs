using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.ReviewMessage;

public sealed record ReviewMessageCommand(Guid Id) : IRequest<bool>;
