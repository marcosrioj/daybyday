using MediatR;

namespace DayByDay.Operations.Business.Backup.Commands.UploadBackup;

internal sealed record UploadBackupCommand(Stream Body, long? Size) : IRequest<Guid>;
