using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Queries.HasReadMemory;

// Whether the assistant that makes the request read the user's memory in the last hour.
internal sealed record HasReadMemoryQuery : IRequest<bool>;
