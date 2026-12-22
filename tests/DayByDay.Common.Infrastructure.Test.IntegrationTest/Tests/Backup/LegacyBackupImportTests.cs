using System.Security.Cryptography;
using System.Text.Json;
using DayByDay.Common.Infrastructure.Storage.Memory;
using DayByDay.Models.Operations.Dtos.Backup;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Security.Common.Domain;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Backup;

// The upgrade from a release that kept archives in a folder on the host. Every archive here is synthetic.
public sealed class LegacyBackupImportTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("day-legacy-");
    private readonly MemoryObjectStore store = new();

    public void Dispose() => root.Delete(true);

    private static byte[] Archive(int questions)
    {
        var snapshot = new BackupSnapshot(
            new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero),
            [],
            [],
            [],
            []
        );
        return BackupArchive.Encode(snapshot with { CreatedUtc = snapshot.CreatedUtc.AddMinutes(questions) });
    }

    // The layout the earlier release wrote: <folder>/<id>/ with the archive and its index.
    private Guid Legacy(string folder, byte[] data, string? digest = null, bool index = true)
    {
        var id = Guid.NewGuid();
        var path = Directory.CreateDirectory(Path.Combine(folder, id.ToString("N"))).FullName;
        File.WriteAllBytes(Path.Combine(path, "backup.daybyday.json"), data);
        if (index)
        {
            var summary = new BackupDto(
                id,
                new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero),
                data.Length,
                "manual",
                0,
                0,
                0
            );
            File.WriteAllBytes(
                Path.Combine(path, "summary.json"),
                JsonSerializer.SerializeToUtf8Bytes(
                    new { Summary = summary, Digest = digest ?? Convert.ToHexString(SHA256.HashData(data)) }
                )
            );
        }
        return id;
    }

    [Fact]
    public async Task TheOwnersArchivesAndEachMembersArchivesLandUnderTheirOwnPrefix()
    {
        var member = Guid.NewGuid();
        var owned = Legacy(root.FullName, Archive(1));
        var held = Legacy(
            Directory.CreateDirectory(Path.Combine(root.FullName, "users", member.ToString("N"))).FullName,
            Archive(2)
        );

        var result = await LegacyBackups.Import(root.FullName, store, default);
        Assert.Equal(new LegacyBackups.Result(2, 0, 0), result);

        var ownerFiles = new BackupFiles(store, OwnerUser.OwnerId, TimeProvider.System);
        var memberFiles = new BackupFiles(store, member, TimeProvider.System);
        Assert.Equal(owned, Assert.Single((await ownerFiles.List(0, 20, default)).Items).Id);
        Assert.Equal(held, Assert.Single((await memberFiles.List(0, 20, default)).Items).Id);
        // Each archive restores from the store exactly as it did from the folder, and nobody sees another's.
        Assert.NotNull(await ownerFiles.Load(owned, default));
        Assert.NotNull(await memberFiles.Load(held, default));
        await Assert.ThrowsAsync<DayByDay.Common.Infrastructure.ApiErrorHandling.Exception.ApiErrorException>(
            () =>
                ownerFiles.Load(held, default)
        );
        // The folder is left as it was.
        Assert.True(File.Exists(Path.Combine(root.FullName, owned.ToString("N"), "backup.daybyday.json")));
    }

    [Fact]
    public async Task ARunAgainSkipsWhatAlreadyArrivedAndAnArchiveThatDoesNotMatchItsDigestIsNeverCopied()
    {
        Legacy(root.FullName, Archive(1));
        var damaged = Legacy(root.FullName, Archive(2), digest: new string('A', 64));
        Legacy(root.FullName, Archive(3), index: false);

        var first = await LegacyBackups.Import(root.FullName, store, default);
        Assert.Equal(new LegacyBackups.Result(1, 0, 2), first);
        Assert.Empty((await store.List(BackupKeys.Folder(OwnerUser.OwnerId, damaged), default)));

        var second = await LegacyBackups.Import(root.FullName, store, default);
        Assert.Equal(new LegacyBackups.Result(0, 1, 2), second);
        Assert.Single(
            (await new BackupFiles(store, OwnerUser.OwnerId, TimeProvider.System).List(0, 20, default)).Items
        );
    }

    [Fact]
    public async Task AFolderThatDoesNotExistImportsNothingAndNamesThatAreNotIdsAreIgnored()
    {
        Assert.Equal(
            new LegacyBackups.Result(0, 0, 0),
            await LegacyBackups.Import(Path.Combine(root.FullName, "absent"), store, default)
        );
        Directory.CreateDirectory(Path.Combine(root.FullName, "notes"));
        File.WriteAllText(Path.Combine(root.FullName, ".removing-leftover"), "x");
        Assert.Equal(
            new LegacyBackups.Result(0, 0, 0),
            await LegacyBackups.Import(root.FullName, store, default)
        );
        Assert.Empty(await store.List(BackupKeys.Root, default));
    }

    [Fact]
    public async Task AStoreThatFailsMidwayLeavesNoArchiveListedAndTheNextRunCopiesIt()
    {
        var id = Legacy(root.FullName, Archive(1));
        store.Down = true;
        var failed = await LegacyBackups.Import(root.FullName, store, default);
        Assert.Equal(new LegacyBackups.Result(0, 0, 1), failed);
        store.Down = false;
        Assert.Empty(
            (await new BackupFiles(store, OwnerUser.OwnerId, TimeProvider.System).List(0, 20, default)).Items
        );
        Assert.Equal(
            new LegacyBackups.Result(1, 0, 0),
            await LegacyBackups.Import(root.FullName, store, default)
        );
        Assert.Equal(
            id,
            Assert
                .Single(
                    (
                        await new BackupFiles(store, OwnerUser.OwnerId, TimeProvider.System).List(
                            0,
                            20,
                            default
                        )
                    ).Items
                )
                .Id
        );
    }
}
