using Microsoft.EntityFrameworkCore;
namespace DayByDay.Planning.Common.Persistence;

public sealed class Item
{
    public Guid Id
    {
        get; set;
    }
    public int Version
    {
        get; set;
    }
    public required byte[] Payload
    {
        get; set;
    }
    public DateTimeOffset CreatedUtc
    {
        get; set;
    }
}
public sealed record Revision(Guid Id, int Version, byte[] Payload);
public sealed record Change(Guid Id, Guid ItemId);
public sealed class PlanningDb(DbContextOptions<PlanningDb> options) : DbContext(options)
{
    public DbSet<Item> Items => Set<Item>();
    public DbSet<Revision> History => Set<Revision>();
    public DbSet<Change> Outbox => Set<Change>();
    protected override void OnModelCreating(ModelBuilder model)
    {
        var items = model.Entity<Item>();
        items.ToTable("items", "planning");
        items.Property(x => x.Id).HasColumnName("id");
        items.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
        items.Property(x => x.CreatedUtc).HasColumnName("created_utc");
        items.Property(x => x.Payload).HasColumnName("payload");
        var history = model.Entity<Revision>();
        history.ToTable("history", "planning").HasKey(x => new { x.Id, x.Version });
        history.Property(x => x.Id).HasColumnName("id");
        history.Property(x => x.Version).HasColumnName("version");
        history.Property(x => x.Payload).HasColumnName("payload");
        history.HasOne<Item>().WithMany().HasForeignKey(x => x.Id).OnDelete(DeleteBehavior.Cascade);
        var outbox = model.Entity<Change>();
        outbox.ToTable("outbox", "planning");
        outbox.Property(x => x.Id).HasColumnName("id");
        outbox.Property(x => x.ItemId).HasColumnName("item_id");
        outbox.HasOne<Item>().WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Cascade);
    }
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        foreach (var entry in ChangeTracker.Entries<Item>().Where(x => x.State is EntityState.Modified or EntityState.Added).ToList())
        {
            if (entry.Entity.Id == Guid.Empty || entry.Entity.Version <= 0 || entry.Entity.Payload.Length < 30)
                throw new InvalidOperationException();
            Outbox.Add(new(Guid.NewGuid(), entry.Entity.Id));
        }
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
    }
}
