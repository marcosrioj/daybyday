using MediatR;

namespace DayByDay.Operations.Business.Backup.Commands.QueueBackup;

public sealed record BackupsQueueBackupCommand : IRequest<Guid>;
