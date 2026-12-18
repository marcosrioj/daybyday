using MediatR;

namespace DayByDay.Operations;

public sealed record BackupQuery : IRequest<BackupReport>;
