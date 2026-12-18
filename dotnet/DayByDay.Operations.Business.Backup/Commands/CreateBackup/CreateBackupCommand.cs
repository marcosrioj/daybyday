using MediatR;

namespace DayByDay.Operations.Business.Backup.Commands.CreateBackup;

internal sealed record CreateBackupCommand() : IRequest<Guid>;
