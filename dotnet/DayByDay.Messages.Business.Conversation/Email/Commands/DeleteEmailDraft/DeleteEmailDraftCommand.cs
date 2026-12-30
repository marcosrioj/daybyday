using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.DeleteEmailDraft;

internal sealed record DeleteEmailDraftCommand(Guid Id) : IRequest<bool>;
