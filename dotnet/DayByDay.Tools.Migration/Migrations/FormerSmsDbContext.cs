using DayByDay.Common.EntityFramework.Core.DbContext;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace DayByDay.Tools.Migration.Migrations;

// Text messages were a module of their own until December 30, 2026. A database from before then has them in the schema sms.
// This context reads what the new tables hold in another form, and renames the permissions of connected assistants.
internal sealed class FormerSmsDbContext(DbContextOptions<FormerSmsDbContext> options)
    : FormerDbContext(options, "sms"),
        IModuleContext<FormerSmsDbContext>
{
    // The last migration that knows the schema sms. A database that stopped before it is brought there first.
    public const string Last = "20261229194901_FreeMessages";

    public static FormerSmsDbContext FromOptions(DbContextOptions<FormerSmsDbContext> options) => new(options);

    // EF creates this table for the migration below, and the module goes on with it.
    public static void ConfigurePostgres(NpgsqlDbContextOptionsBuilder options) =>
        MessagesDbContext.ConfigurePostgres(options);

    // What a user let OpenAI do with the texts to one phone.
    public sealed record Choice(Guid Id, Guid UserId, bool Reading, bool Sorting, DateTimeOffset? RevokedUtc);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        var phones = modelBuilder.Entity<Choice>();
        phones.ToTable("phones", "sms", table => table.ExcludeFromMigrations());
        phones.HasKey(row => row.Id);
        phones.Property(row => row.Id).HasColumnName("id");
        phones.Property(row => row.UserId).HasColumnName("user_id");
        phones.Property(row => row.Reading).HasColumnName("reading");
        phones.Property(row => row.Sorting).HasColumnName("sorting");
        phones.Property(row => row.RevokedUtc).HasColumnName("revoked_utc");
    }

    // The phones that are connected. A disconnected one takes no more texts.
    public Task<Choice[]> Choices(CancellationToken ct) =>
        Set<Choice>().AsNoTracking().Where(row => row.RevokedUtc == null).ToArrayAsync(ct);

    // The assistants stay connected, with the same permissions under the names of today and none besides.
    public static async Task RenamePermissions(SecurityDbContext security, CancellationToken ct)
    {
        await security.OAuthRequests.ExecuteUpdateAsync(
            set =>
                set.SetProperty(
                    row => row.Scopes,
                    row => row.Scopes.Replace("mail:", "messages:email:").Replace("sms:", "messages:sms:")
                ),
            ct
        );
        await security.OAuthGrants.ExecuteUpdateAsync(
            set =>
                set.SetProperty(
                    row => row.Scopes,
                    row => row.Scopes.Replace("mail:", "messages:email:").Replace("sms:", "messages:sms:")
                ),
            ct
        );
        await security.OAuthTokens.ExecuteUpdateAsync(
            set =>
                set.SetProperty(
                    row => row.Scopes,
                    row => row.Scopes.Replace("mail:", "messages:email:").Replace("sms:", "messages:sms:")
                ),
            ct
        );
    }

    [DbContext(typeof(FormerSmsDbContext))]
    [Migration("20261230000000_FormerSms")]
    private sealed class DropHistory : Microsoft.EntityFrameworkCore.Migrations.Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder) =>
            migrationBuilder.DropTable(name: "ef_migrations", schema: "sms");
    }
}
