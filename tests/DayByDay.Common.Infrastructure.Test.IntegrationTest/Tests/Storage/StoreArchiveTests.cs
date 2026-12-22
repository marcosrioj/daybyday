using System.Formats.Tar;
using DayByDay.Api.Host.Configuration;
using DayByDay.Common.Infrastructure.Storage.Memory;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Storage;

// The tar that carries the store between installations and providers. Every file here is synthetic.
public sealed class StoreArchiveTests
{
    [Fact]
    public async Task EveryFileTravelsThroughATarIntoAnotherStoreUnchanged()
    {
        var source = new MemoryObjectStore();
        var big = new byte[3 * 1024 * 1024];
        new Random(7).NextBytes(big);
        await source.Put("attachments/user/one", new byte[] { 1, 2, 3 }, null, default);
        await source.Put("backups/user/id/summary.json", "{}"u8.ToArray(), null, default);
        await source.Put("backups/user/id/backup.daybyday.json", big, null, default);
        await source.Put("private/area/note", new byte[] { 0 }, null, default);
        // Anything outside the installation's areas is not part of it.
        await source.Put("contract/other", new byte[] { 9 }, null, default);

        using var tar = new MemoryStream();
        Assert.Equal(4, await StoreArchive.Export(source, tar, default));
        tar.Position = 0;
        var target = new MemoryObjectStore();
        Assert.Equal((4, 0), await StoreArchive.Import(target, tar, default));

        Assert.Equal(
            (await source.List("attachments/", default)).Select(item => item.Key),
            (await target.List("attachments/", default)).Select(item => item.Key)
        );
        Assert.Equal(new byte[] { 1, 2, 3 }, await target.Get("attachments/user/one", default));
        var restored = await target.Get("backups/user/id/backup.daybyday.json", default);
        Assert.True(big.AsSpan().SequenceEqual(restored));
        Assert.Null(await target.Get("contract/other", default));
    }

    [Fact]
    public async Task ATarCannotWriteOutsideTheAreasOrWithAnUnsafeName()
    {
        using var tar = new MemoryStream();
        await using (var writer = new TarWriter(tar, TarEntryFormat.Pax, leaveOpen: true))
        {
            foreach (
                var name in new[]
                {
                    "../evil",
                    "/absolute",
                    "other/x",
                    "attachments/../x",
                    "attachments/a b",
                    "attachments/ok",
                }
            )
            {
                await writer.WriteEntryAsync(
                    new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = new MemoryStream([1]) }
                );
            }
            await writer.WriteEntryAsync(new PaxTarEntry(TarEntryType.Directory, "attachments/dir"));
            await writer.WriteEntryAsync(
                new PaxTarEntry(TarEntryType.SymbolicLink, "attachments/link") { LinkName = "/etc/passwd" }
            );
        }
        tar.Position = 0;
        var store = new MemoryObjectStore();
        var (stored, refused) = await StoreArchive.Import(store, tar, default);
        Assert.Equal(1, stored);
        Assert.Equal(7, refused);
        Assert.Equal(
            ["attachments/ok"],
            (await store.List("attachments/", default)).Select(item => item.Key)
        );
        Assert.Empty(await store.List("backups/", default));
    }

    [Fact]
    public async Task AnEmptyStoreMakesAnEmptyButValidTar()
    {
        using var tar = new MemoryStream();
        Assert.Equal(0, await StoreArchive.Export(new MemoryObjectStore(), tar, default));
        tar.Position = 0;
        Assert.Equal((0, 0), await StoreArchive.Import(new MemoryObjectStore(), tar, default));
    }
}
