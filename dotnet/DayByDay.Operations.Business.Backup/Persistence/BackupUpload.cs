using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Operations.Business.Backup.Archive;
using Microsoft.AspNetCore.Http;

namespace DayByDay.Operations.Business.Backup.Persistence;

internal static class BackupUpload
{
    public static async Task<byte[]> Read(Stream body, long? length, CancellationToken ct)
    {
        if (length > BackupArchive.MaxBytes)
        {
            throw TooLarge();
        }

        using var buffer = new MemoryStream((int)(length ?? 0));
        var chunk = new byte[65536];
        try
        {
            int count;
            while ((count = await body.ReadAsync(chunk, ct)) > 0)
            {
                if (buffer.Length + count > BackupArchive.MaxBytes)
                {
                    throw TooLarge();
                }
                buffer.Write(chunk, 0, count);
            }
        }
        catch (BadHttpRequestException exception)
            when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            throw TooLarge();
        }
        if (length.HasValue && length.Value != buffer.Length)
        {
            throw BackupArchive.Invalid();
        }
        return buffer.ToArray();
    }

    private static ApiErrorException TooLarge() => new("backup_too_large", 413);
}
