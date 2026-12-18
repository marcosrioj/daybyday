using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace DayByDay.Planning.Common.Persistence.DbContext.Rules;

internal static class TaskItemSaveRules
{
    public static void Validate(IEnumerable<EntityEntry<Item>> entries, ChangeTracker tracker)
    {
        var revisions = tracker
            .Entries<Revision>()
            .Where(entry => entry.State == EntityState.Added)
            .Select(entry => (entry.Entity.Id, entry.Entity.Version))
            .ToHashSet();

        foreach (var entry in entries)
        {
            var item = entry.Entity;
            if (
                item.Id == Guid.Empty
                || item.Version <= 0
                || item.Payload.Length < 30
                || item.CreatedUtc.Offset != TimeSpan.Zero
            )
            {
                throw new InvalidOperationException("Invalid encrypted planning item.");
            }

            var previous =
                entry.State == EntityState.Added ? 0 : entry.Property(x => x.Version).OriginalValue;
            if (item.Version != previous + 1 || (previous != 0 && !revisions.Contains((item.Id, previous))))
            {
                throw new InvalidOperationException("Planning item revision is inconsistent.");
            }
        }
    }
}
