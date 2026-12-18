using System.Text.Json;

namespace DayByDay.Tools.Integrations;

internal sealed class ChatProfile
{
    public Guid HostId { get; init; } = Guid.NewGuid();
    public string Client { get; set; } = Authorization.Dynamic;
    public string? Subject { get; set; }
    public PlanReceipt? Last { get; set; }
}

// This isolated registration is local to the CLI. No OAuth credentials are persisted.
internal sealed class ChatStore : IDisposable
{
    private readonly FileStream lease;
    private readonly string filename;
    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    public ChatStore(string home)
    {
        if (OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException();
        }

        var folder = Directory.CreateDirectory(
            Path.Combine(home, "providers"),
            Private | UnixFileMode.UserExecute
        );
        if (folder.LinkTarget != null || folder.UnixFileMode != (Private | UnixFileMode.UserExecute))
        {
            throw new ProviderError("invalid_path");
        }

        filename = Path.Combine(folder.FullName, "registration.json");
        lease = new FileStream(
            filename + ".lock",
            new FileStreamOptions
            {
                Mode = FileMode.OpenOrCreate,
                Access = FileAccess.ReadWrite,
                Share = FileShare.None,
                UnixCreateMode = Private,
            }
        );
    }

    public async Task<ChatProfile> OpenAsync()
    {
        if (!File.Exists(filename))
        {
            return new ChatProfile();
        }

        if (
            OperatingSystem.IsWindows()
            || new FileInfo(filename).LinkTarget != null
            || File.GetUnixFileMode(filename) != Private
        )
        {
            throw new ProviderError("invalid_path");
        }
        return JsonSerializer.Deserialize<ChatProfile>(await File.ReadAllBytesAsync(filename))
            ?? throw new ProviderError("invalid_profile");
    }

    public async Task SaveAsync(ChatProfile profile)
    {
        if (OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException();
        }

        var temp = filename + "." + Guid.NewGuid().ToString("N");
        await using (
            var writer = new FileStream(
                temp,
                new FileStreamOptions
                {
                    Mode = FileMode.CreateNew,
                    Access = FileAccess.Write,
                    UnixCreateMode = Private,
                    Share = FileShare.None,
                }
            )
        )
        {
            await JsonSerializer.SerializeAsync(writer, profile);
            writer.Flush(flushToDisk: true);
        }
        File.Move(temp, filename, true);
    }

    public void Dispose()
    {
        lease.Dispose();
    }
}
