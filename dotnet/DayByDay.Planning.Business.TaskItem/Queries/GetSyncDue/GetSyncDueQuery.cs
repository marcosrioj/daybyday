using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetSyncDue;

// Whether a connected provider should be read or written now.
internal sealed record GetSyncDueQuery : IRequest<bool>;
