using DayByDay.Planning.Common.Persistence.DbContext.Rules;
using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Common.Persistence.DbContext;

public sealed class PlanningDbContext(DbContextOptions<PlanningDbContext> options)
    : Microsoft.EntityFrameworkCore.DbContext(options)
{
    public DbSet<Item> Items => Set<Item>();
    public DbSet<Revision> History => Set<Revision>();
    public DbSet<Change> Outbox => Set<Change>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PlanningDbContext).Assembly);

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        PrepareChanges();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        PrepareChanges();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void PrepareChanges()
    {
        var entries = ChangeTracker.Entries<Item>()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified)
            .ToArray();
        TaskItemSaveRules.Validate(entries, ChangeTracker);

        foreach (var entry in entries)
            Outbox.Add(new Change { Id = Guid.NewGuid(), ItemId = entry.Entity.Id });
    }
}
