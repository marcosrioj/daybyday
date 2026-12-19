using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Assistant.Business.OpenAi.Storage;

// Owner-only JSON files for OpenAI credentials and choices. Each write replaces one file atomically.
internal sealed class PrivateFile(string? directory)
{
    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private readonly Lock gate = new();

    public bool Available =>
        !OperatingSystem.IsWindows()
        && !string.IsNullOrEmpty(directory)
        && Path.IsPathFullyQualified(directory)
        && Directory.Exists(directory);

    public T? Read<T>(string name)
        where T : class
    {
        if (OperatingSystem.IsWindows() || !Available)
        {
            return null;
        }
        var target = Path.Combine(directory!, name);
        try
        {
            lock (gate)
            {
                if (File.GetUnixFileMode(target) != Private || File.ResolveLinkTarget(target, false) != null)
                {
                    throw Unavailable();
                }
                return JsonSerializer.Deserialize<T>(File.ReadAllText(target)) ?? throw Unavailable();
            }
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            throw Unavailable();
        }
    }

    public void Write<T>(string name, T value)
    {
        if (OperatingSystem.IsWindows() || !Available)
        {
            throw Unavailable();
        }
        var target = Path.Combine(directory!, name);
        var temporary = target + "." + Guid.NewGuid().ToString("N");
        try
        {
            lock (gate)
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
                    JsonSerializer.Serialize(file, value);
                    file.Flush(flushToDisk: true);
                }
                File.Move(temporary, target, overwrite: true);
            }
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

    private static ApiErrorException Unavailable() => new("openai_storage_unavailable", 503);
}
