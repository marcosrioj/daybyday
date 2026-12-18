using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Knowledge.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace DayByDay.Tools.Migration.Runners;

// Read the released array column only while both representations exist in the offline transaction.
internal sealed class QuestionTagUpgrade(DbContextOptions<QuestionTagUpgrade> options) : DbContext(options)
{
    private const string Initial = "20261218174852_InitialQuestions";
    private const string Related = "20261218180154_AddRelatedTags";
    private const int BatchSize = 200;

    private sealed record LegacyQuestion(Guid Id, string[] Tags);

    protected override void OnModelCreating(ModelBuilder builder)
    {
        var rows = builder.Entity<LegacyQuestion>().HasNoKey().ToView("questions", "knowledge");
        rows.Property(row => row.Id).HasColumnName("id");
        rows.Property(row => row.Tags).HasColumnName("tags").HasColumnType("text[]");
    }

    public static async Task Apply(KnowledgeDbContext db, string lastMigration, CancellationToken ct)
    {
        if (lastMigration is not (Initial or Related))
        {
            return;
        }

        var transaction = db.Database.CurrentTransaction
            ?? throw new InvalidOperationException("Tag conversion requires the deployment transaction.");
        await db.Database.MigrateAsync(Related, ct);
        var options = new DbContextOptionsBuilder<QuestionTagUpgrade>()
            .UseNpgsql(db.Database.GetDbConnection())
            .Options;
        await using var legacy = new QuestionTagUpgrade(options);
        await legacy.Database.UseTransactionAsync(transaction.GetDbTransaction(), ct);

        Guid? cursor = null;
        while (true)
        {
            var rows = legacy.Set<LegacyQuestion>().AsNoTracking();
            if (cursor is Guid last)
            {
                rows = rows.Where(row => row.Id.CompareTo(last) > 0);
            }
            var batch = await rows.OrderBy(row => row.Id).Take(BatchSize).ToArrayAsync(ct);
            if (batch.Length == 0)
            {
                return;
            }

            await CopyBatch(db, batch, ct);
            cursor = batch[^1].Id;
        }
    }

    private static async Task CopyBatch(KnowledgeDbContext db, LegacyQuestion[] batch, CancellationToken ct)
    {
        // The original writer already normalized and deduplicated names in input order.
        var names = batch.SelectMany(row => row.Tags).Distinct(StringComparer.Ordinal).ToArray();
        var ids = await db
            .Tags.AsNoTracking()
            .Where(tag => names.Contains(tag.Name))
            .ToDictionaryAsync(tag => tag.Name, tag => tag.Id, ct);
        foreach (var name in names)
        {
            if (ids.ContainsKey(name))
            {
                continue;
            }
            var tag = new Tag { Id = Guid.NewGuid(), Name = name };
            db.Tags.Add(tag);
            ids.Add(name, tag.Id);
        }
        foreach (var row in batch)
        {
            for (var position = 0; position < row.Tags.Length; position++)
            {
                db.QuestionTags.Add(
                    new QuestionTag
                    {
                        QuestionId = row.Id,
                        TagId = ids[row.Tags[position]],
                        Position = position,
                    }
                );
            }
        }
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }
}
