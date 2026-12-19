using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Assistant.Business.ChatGpt.OpenAi;

// One private file holds the registration, rotating tokens and the selected model.
internal sealed class ChatGptStore(string? directory)
{
    private const string FileName = "chatgpt.json";
    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private readonly Lock gate = new();

    public bool Available =>
        !OperatingSystem.IsWindows()
        && !string.IsNullOrEmpty(directory)
        && Path.IsPathFullyQualified(directory)
        && Directory.Exists(directory);

    public ChatGptProfile? Read()
    {
        if (OperatingSystem.IsWindows() || !Available)
        {
            return null;
        }
        var target = Path.Combine(directory!, FileName);
        try
        {
            lock (gate)
            {
                if (File.GetUnixFileMode(target) != Private || File.ResolveLinkTarget(target, false) != null)
                {
                    throw Unavailable();
                }
                return JsonSerializer.Deserialize<ChatGptProfile>(File.ReadAllText(target))
                    ?? throw Unavailable();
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

    public void Write(ChatGptProfile profile)
    {
        if (OperatingSystem.IsWindows() || !Available)
        {
            throw Unavailable();
        }
        var target = Path.Combine(directory!, FileName);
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
                    JsonSerializer.Serialize(file, profile);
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

    private static ApiErrorException Unavailable() => new("chatgpt_unavailable", 503);
}
