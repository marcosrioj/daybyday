using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Mail.Business.Message.Sync;

// A private file beside the Google grant. Writes replace the file atomically under one lock.
internal sealed class MailStore(string? directory)
{
    private const string FileName = "gmail.json";
    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private readonly Lock gate = new();

    private bool Available =>
        !OperatingSystem.IsWindows()
        && !string.IsNullOrEmpty(directory)
        && Path.IsPathFullyQualified(directory)
        && Directory.Exists(directory);

    public MailState Read()
    {
        lock (gate)
        {
            return Load();
        }
    }

    public MailState Update(Func<MailState, MailState> change)
    {
        lock (gate)
        {
            var next = change(Load());
            Save(next);
            return next;
        }
    }

    private MailState Load()
    {
        if (OperatingSystem.IsWindows() || !Available)
        {
            return new MailState();
        }
        var target = Path.Combine(directory!, FileName);
        try
        {
            if (File.GetUnixFileMode(target) != Private || File.ResolveLinkTarget(target, false) != null)
            {
                throw Unavailable();
            }
            return JsonSerializer.Deserialize<MailState>(File.ReadAllText(target)) ?? throw Unavailable();
        }
        catch (FileNotFoundException)
        {
            return new MailState();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            throw Unavailable();
        }
    }

    private void Save(MailState state)
    {
        if (OperatingSystem.IsWindows() || !Available)
        {
            throw Unavailable();
        }
        var target = Path.Combine(directory!, FileName);
        var temporary = target + "." + Guid.NewGuid().ToString("N");
        try
        {
            using (
                var file = new FileStream(
                    temporary,
                    new FileStreamOptions
                    {
                        Mode = FileMode.CreateNew,
                        Access = FileAccess.Write,
                        Share = FileShare.None,
                        UnixCreateMode = Private,
                    }
                )
            )
            {
                JsonSerializer.Serialize(file, state);
                file.Flush(flushToDisk: true);
            }
            File.Move(temporary, target, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw Unavailable();
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static ApiErrorException Unavailable() => new("mail_unavailable", 503);
}
