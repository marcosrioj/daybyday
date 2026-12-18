using System.Data;
using DayByDay.Common.EntityFramework.Core.DbContext;
using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Maintenance;

public sealed class MaintenanceLockTests
{
    [Fact]
    public async Task MaintenanceGuardsRejectCallsOutsideTheSharedTransaction()
    {
        await using var source = NpgsqlDataSource.Create("Host=localhost;Database=maintenance");
        await using var connection = source.CreateConnection();
        await using var security = ModuleDbContext.Create<SecurityDbContext>(connection);

        Assert.Same(connection, security.Database.GetDbConnection());
        Assert.Null(security.Database.CurrentTransaction);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            security.AcquireLock(7443001, CancellationToken.None)
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            security.RequireOfflineRotation(CancellationToken.None)
        );
        Assert.Equal(ConnectionState.Closed, connection.State);
    }
}
