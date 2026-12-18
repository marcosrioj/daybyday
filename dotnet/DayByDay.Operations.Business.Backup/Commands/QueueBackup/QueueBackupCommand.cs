using MediatR;

namespace DayByDay.Operations;

public sealed record QueueBackupCommand : IRequest<Guid>;
