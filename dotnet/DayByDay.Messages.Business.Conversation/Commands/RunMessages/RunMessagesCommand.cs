using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.RunMessages;

// Does everything about text messages that is due for the current user. True when there was something.
public sealed record RunMessagesCommand : IRequest<bool>;
