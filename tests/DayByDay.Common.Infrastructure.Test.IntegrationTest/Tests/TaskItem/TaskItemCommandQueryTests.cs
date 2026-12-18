using System.Data;
using System.Security.Cryptography;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Extensions;
using DayByDay.Planning.Common.Domain.Models;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.TaskItem;

public sealed class TaskItemCommandQueryTests
{
    private static ServiceProvider BuildProvider() =>
        new ServiceCollection()
            .AddSingleton(TimeProvider.System)
            .AddSingleton<Vault>()
            .AddSingleton(_ =>
                NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Database=fixture;Username=fixture")
            )
            .AddTaskItemBusiness()
            .BuildServiceProvider(validateScopes: true);

    [Fact]
    public async Task InvalidRequestsFailBeforeDatabaseAccess()
    {
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ITaskItemService>();
        var db = scope.ServiceProvider.GetRequiredService<PlanningDbContext>();
        var id = Guid.NewGuid();

        var create = await Assert.ThrowsAsync<ApiErrorException>(() =>
            service.Create(new TaskItemCreateRequestDto(id, "test", Version: 1), default)
        );
        var update = await Assert.ThrowsAsync<ApiErrorException>(() =>
            service.Update(id, new TaskItemUpdateRequestDto(Guid.NewGuid(), "test", Version: 1), default)
        );
        var list = await Assert.ThrowsAsync<ApiErrorException>(() => service.List(0, 201, default));

        Assert.Equal("invalid_item", create.Message);
        Assert.Equal("invalid_id", update.Message);
        Assert.Equal("invalid_page", list.Message);
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.Equal(ConnectionState.Closed, db.Database.GetDbConnection().State);
    }

    [Fact]
    public async Task MissingHistoryRejectsChangesBeforeOutboxGeneration()
    {
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PlanningDbContext>();
        Assert.Same(
            scope.ServiceProvider.GetRequiredService<NpgsqlConnection>(),
            db.Database.GetDbConnection()
        );
        var item = new Item
        {
            Id = Guid.NewGuid(),
            Version = 1,
            Payload = new byte[64],
            CreatedUtc = DateTimeOffset.UnixEpoch,
        };
        db.Attach(item);
        item.Version++;

        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        Assert.Empty(db.Outbox.Local);
    }

    [Fact]
    public void EncryptedContentRemainsCompatibleWithPreviouslyStoredItems()
    {
        using var vault = new Vault(TimeProvider.System);
        vault.Start(RandomNumberGenerator.GetBytes(32), 5);
        var original = new TaskItemDto(
            Guid.NewGuid(),
            "test",
            "description",
            "list",
            "tags",
            3,
            new DateOnly(2026, 1, 16),
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch.AddHours(1),
            "event",
            "weekly",
            true,
            true,
            4
        );
        var purpose = $"item/{original.Id}/{original.Version}";

        var content = vault.Decrypt<TaskItemContent>(purpose, vault.Encrypt(purpose, original));
        var restored = vault.Decrypt<TaskItemDto>(purpose, vault.Encrypt(purpose, content));

        Assert.Equal(original, restored);
    }
}
