using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.RunMailboxImport;

// One page of an import, with everything that decides when the next one comes.
internal sealed record RunMailboxImportCommand(Guid ImportId) : IRequest<bool>;
