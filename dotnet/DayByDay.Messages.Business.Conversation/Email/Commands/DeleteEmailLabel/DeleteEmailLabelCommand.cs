using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.DeleteEmailLabel;

internal sealed record DeleteEmailLabelCommand(string Id, Guid? AccountId) : IRequest<bool>;
