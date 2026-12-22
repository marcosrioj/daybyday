using DayByDay.Api.Host.Extensions;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Security.Common.Domain;
using Npgsql;

namespace DayByDay.Api.Host.Configuration;

// The offline upgrade step of the Docker installation. Earlier releases kept attachments as database bytes and backups as
// files in a folder on the host. This copies both into the object store, reading each one back before it counts, and
// leaves the old copies alone, so it can run again. The attachment bytes leave the database only after they are verified in
// the store. The folder is mounted read-only for this run and named by DAY_IMPORT_BACKUP_DIR.
internal static class FileImport
{
    public static async Task<int> Run(Machine machine, NpgsqlDataSource db)
    {
        using var provider = new ServiceCollection()
            .AddSingleton(machine)
            .AddSingleton(db)
            .AddFeatures()
            .BuildServiceProvider();
        var store = provider.GetRequiredService<IObjectStore>();
        if (!(await store.Status(default)).Reachable)
        {
            Console.Error.WriteLine("The object store does not answer. Nothing was imported.");
            return 1;
        }
        var failed = false;
        foreach (var area in provider.GetServices<IStorageArea>())
        {
            var moved = await area.Move(default);
            Console.WriteLine($"{area.Name}: {moved} moved into the store.");
        }
        if (Environment.GetEnvironmentVariable("DAY_IMPORT_BACKUP_DIR") is { Length: > 0 } folder)
        {
            var result = await LegacyBackups.Import(folder, store, default);
            Console.WriteLine(
                $"backups: {result.Imported} copied, {result.Skipped} already there, {result.Failed} failed."
            );
            failed |= result.Failed > 0;
        }
        return failed ? 1 : 0;
    }
}
