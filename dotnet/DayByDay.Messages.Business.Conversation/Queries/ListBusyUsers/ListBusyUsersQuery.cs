using MediatR;

namespace DayByDay.Messages.Business.Conversation.Queries.ListBusyUsers;

// The users who have something about text messages due now, and with Old also those with something to delete.
internal sealed record ListBusyUsersQuery(bool Old) : IRequest<Guid[]>;
