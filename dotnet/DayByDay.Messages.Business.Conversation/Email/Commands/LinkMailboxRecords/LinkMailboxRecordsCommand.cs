using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.LinkMailboxRecords;

// The last part of an import: finds the emails that tasks and events came from. It looks at one page of what is saved here.
internal sealed record LinkMailboxRecordsCommand(Guid ImportId) : IRequest<bool>;
