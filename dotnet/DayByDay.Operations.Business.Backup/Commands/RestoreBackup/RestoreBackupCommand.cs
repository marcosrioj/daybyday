using MediatR;

namespace DayByDay.Operations.Business.Backup.Commands.RestoreBackup;

internal sealed record RestoreBackupCommand(Guid Id, string Confirmation) : IRequest<Guid>;
