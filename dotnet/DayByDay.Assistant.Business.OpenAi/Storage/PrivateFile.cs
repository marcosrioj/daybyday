using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Assistant.Business.OpenAi.Storage;

// Owner-only JSON files for OpenAI credentials and choices. Each write replaces one file atomically.
internal sealed class PrivateFile(string? directory) : IOpenAiStore
{
    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private readonly Lock gate = new();

    public bool Available =>
        !OperatingSystem.IsWindows()
        && !string.IsNullOrEmpty(directory)
        && Path.IsPathFullyQualified(directory)
        && Directory.Exists(directory);

    public T? Read<T>(string name)
        where T : class => ReadText(name) is { } text ? Deserialize<T>(text) ?? throw Unavailable() : null;

    // The stored text of one file, or null when there is none. It applies the same checks as every other read:
    // a file with any mode but 0600, or a link, reads as unavailable.
    public string? ReadText(string name)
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
                return File.ReadAllText(target);
            }
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw Unavailable();
        }
    }

    public bool Exists(string name) =>
        !OperatingSystem.IsWindows() && Available && File.Exists(Path.Combine(directory!, name));

    // Deletes one file. A missing file is already gone.
    public void Delete(string name)
    {
        if (OperatingSystem.IsWindows() || !Available)
        {
            return;
        }
        File.Delete(Path.Combine(directory!, name));
    }

    // Removes the folder when nothing is left in it. A folder that still holds something stays.
    public void DeleteEmptyDirectory()
    {
        if (OperatingSystem.IsWindows() || !Available)
        {
            return;
        }
        try
        {
            Directory.Delete(directory!, false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Not empty, or not ours to remove.
        }
    }

    private static T? Deserialize<T>(string text)
        where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(text);
        }
        catch (JsonException)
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
