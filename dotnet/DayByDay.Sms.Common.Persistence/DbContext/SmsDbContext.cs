using DayByDay.Common.EntityFramework.Core.DbContext;
using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace DayByDay.Sms.Common.Persistence.DbContext;

// Rows of a user carry their user_id and are filtered by UserScope. The other tables belong to the installation: the
// numbers, who opted out, what was spent and the limits. They name no user.
public sealed class SmsDbContext(DbContextOptions<SmsDbContext> options)
    : ModuleDbContext(options, "sms"),
        IModuleContext<SmsDbContext>
{
    public static SmsDbContext FromOptions(DbContextOptions<SmsDbContext> options) => new(options);

    public static void ConfigurePostgres(NpgsqlDbContextOptionsBuilder options) =>
        options.MigrationsHistoryTable("ef_migrations", "sms");

    // The user whose rows this context sees. Empty matches nothing, so a context nobody scoped fails closed. Work that has
    // no user yet, such as a message that arrives, asks for every row with IgnoreQueryFilters.
    public Guid UserScope { get; set; }

    public DbSet<InstallationEntry> Installations => Set<InstallationEntry>();
    public DbSet<LineEntry> Lines => Set<LineEntry>();
    public DbSet<ContactEntry> Contacts => Set<ContactEntry>();
    public DbSet<SuppressionEntry> Suppressions => Set<SuppressionEntry>();
    public DbSet<UsageEntry> Usage => Set<UsageEntry>();
    public DbSet<CounterEntry> Counters => Set<CounterEntry>();

    public DbSet<AssignmentEntry> Assignments => Set<AssignmentEntry>();
    public DbSet<ReceiptEntry> Receipts => Set<ReceiptEntry>();
    public DbSet<PhoneEntry> Phones => Set<PhoneEntry>();
    public DbSet<VerificationEntry> Verifications => Set<VerificationEntry>();
    public DbSet<ParticipantEntry> Participants => Set<ParticipantEntry>();
    public DbSet<ConsentEntry> Consents => Set<ConsentEntry>();
    public DbSet<ConversationEntry> Conversations => Set<ConversationEntry>();
    public DbSet<LinkEntry> Links => Set<LinkEntry>();
    public DbSet<MessageEntry> Messages => Set<MessageEntry>();
    public DbSet<DispatchEntry> Dispatches => Set<DispatchEntry>();
    public DbSet<AttemptEntry> Attempts => Set<AttemptEntry>();
    public DbSet<TransitionEntry> Transitions => Set<TransitionEntry>();
    public DbSet<ReminderEntry> Reminders => Set<ReminderEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SmsDbContext).Assembly);
        modelBuilder.Entity<AssignmentEntry>().HasQueryFilter(row => row.UserId == UserScope);
        modelBuilder.Entity<ReceiptEntry>().HasQueryFilter(row => row.UserId == UserScope);
        modelBuilder.Entity<PhoneEntry>().HasQueryFilter(row => row.UserId == UserScope);
        modelBuilder.Entity<VerificationEntry>().HasQueryFilter(row => row.UserId == UserScope);
        modelBuilder.Entity<ParticipantEntry>().HasQueryFilter(row => row.UserId == UserScope);
        modelBuilder.Entity<ConsentEntry>().HasQueryFilter(row => row.UserId == UserScope);
        modelBuilder.Entity<ConversationEntry>().HasQueryFilter(row => row.UserId == UserScope);
        modelBuilder.Entity<LinkEntry>().HasQueryFilter(row => row.UserId == UserScope);
        modelBuilder.Entity<MessageEntry>().HasQueryFilter(row => row.UserId == UserScope);
        modelBuilder.Entity<DispatchEntry>().HasQueryFilter(row => row.UserId == UserScope);
        modelBuilder.Entity<AttemptEntry>().HasQueryFilter(row => row.UserId == UserScope);
        modelBuilder.Entity<TransitionEntry>().HasQueryFilter(row => row.UserId == UserScope);
        modelBuilder.Entity<ReminderEntry>().HasQueryFilter(row => row.UserId == UserScope);
    }
}
