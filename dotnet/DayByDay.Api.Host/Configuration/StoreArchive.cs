using System.Formats.Tar;
using DayByDay.Common.Infrastructure.Storage;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Common.Infrastructure.Storage.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Api.Host.Configuration;

// Copies every stored file to or from a tar stream, through the S3 API alone. The installation's own backup uses it, and
// so does a move to another provider: export from one store, point the app at the other and import. A key is the name
// of its entry, and an entry whose name is not a valid key is refused, so a tar from anywhere cannot write outside the
// bucket's areas. Nothing is printed to standard output, because that is where the tar goes.
public static class StoreArchive
{
    // One file is at most this large. Attachments and backup archives are far smaller.
    public const long MaxEntryBytes = 256L * 1024 * 1024;

    public static async Task<int> Export(IObjectStore store, Stream output, CancellationToken ct)
    {
        var count = 0;
        await using var writer = new TarWriter(output, TarEntryFormat.Pax, leaveOpen: true);
        foreach (var root in ObjectKeys.Roots)
        {
            foreach (var item in await store.List(root, ct))
            {
                // A file deleted since the listing is no longer part of the installation.
                if (await store.Get(item.Key, ct) is not { } bytes)
                {
                    continue;
                }
                using var body = new MemoryStream(bytes, writable: false);
                await writer.WriteEntryAsync(
                    new PaxTarEntry(TarEntryType.RegularFile, item.Key)
                    {
                        DataStream = body,
                        ModificationTime = item.ModifiedUtc,
                        Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
                    },
                    ct
                );
                count++;
            }
        }
        return count;
    }

    // Returns how many files were stored and how many were refused. Each stored file is read back and compared.
    public static async Task<(int Stored, int Refused)> Import(
        IObjectStore store,
        Stream input,
        CancellationToken ct
    )
    {
        int stored = 0,
            refused = 0;
        await using var reader = new TarReader(input, leaveOpen: true);
        while (await reader.GetNextEntryAsync(copyData: false, ct) is { } entry)
        {
            if (
                entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile)
                || !ObjectKeys.Valid(entry.Name)
                || !ObjectKeys.Roots.Any(root => entry.Name.StartsWith(root, StringComparison.Ordinal))
                || entry.Length > MaxEntryBytes
                || entry.DataStream is null
            )
            {
                refused++;
                continue;
            }
            using var buffer = new MemoryStream();
            await entry.DataStream.CopyToAsync(buffer, ct);
            var bytes = buffer.ToArray();
            await store.Put(entry.Name, bytes, "application/octet-stream", ct);
            if (!(await store.Get(entry.Name, ct))?.AsSpan().SequenceEqual(bytes) is true)
            {
                refused++;
                continue;
            }
            stored++;
        }
        return (stored, refused);
    }

    public static IObjectStore FromEnvironment() =>
        new ServiceCollection().AddObjectStorage().BuildServiceProvider().GetRequiredService<IObjectStore>();
}
