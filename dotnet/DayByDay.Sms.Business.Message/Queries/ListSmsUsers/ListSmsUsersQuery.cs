using MediatR;

namespace DayByDay.Sms.Business.Message.Queries.ListSmsUsers;

// The users who have something about text messages due now, and with Old also those with something to delete.
internal sealed record ListSmsUsersQuery(bool Old) : IRequest<Guid[]>;
