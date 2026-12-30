using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.CancelMailboxImport;

// Ends the copying of earlier mail. What is here already stays.
internal sealed record CancelMailboxImportCommand(Guid AccountId) : IRequest<bool>;
