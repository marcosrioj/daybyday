using System.Data;
using System.Security.Cryptography;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Controllers;
using DayByDay.Planning.Business.TaskItem.Extensions;
using DayByDay.Planning.Common.Domain.Models;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Mvc.Infrastructure;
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
    public async Task InstalledAppRetiresLocalRoutesAndProvidesNoPrivateCounts()
    {
        await using var provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton(TimeProvider.System)
            .AddSingleton<Vault>()
            .AddSingleton(_ =>
                NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Database=fixture;Username=fixture")
            )
            .AddTaskItemBusiness()
            .AddControllers()
            .AddApplicationPart(typeof(TaskItemController).Assembly)
            .Services.BuildServiceProvider();
        var actions = provider
            .GetRequiredService<IActionDescriptorCollectionProvider>()
            .ActionDescriptors.Items;
        Assert.Contains(actions, action =>
            action.AttributeRouteInfo?.Template == "api/planning/google-tasks"
        );
        Assert.DoesNotContain(actions, action =>
            action.AttributeRouteInfo?.Template?.StartsWith("api/planning/tasks", StringComparison.Ordinal)
            == true
        );
        var service = provider.GetRequiredService<ITaskItemService>();
        var today = await service.Today(default);
        Assert.False(today.Available);
        Assert.Null(today.Pending);
        Assert.Null(today.Overdue);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            service.Create(new(Guid.NewGuid(), "Hidden"), default)
        );
        Assert.Equal(404, error.Status);
        await Assert.ThrowsAsync<ApiErrorException>(() => service.List(0, 20, default));
        await Assert.ThrowsAsync<ApiErrorException>(() => service.History(Guid.NewGuid(), default));
    }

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

    [Theory]
    [InlineData("note")]
    [InlineData("event")]
    public async Task LegacyKindsCannotBeCreatedOrUpdatedEvenWithAValidDate(string kind)
    {
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ITaskItemService>();
        var id = Guid.NewGuid();
        var date = new DateOnly(2026, 12, 18);
        var create = await Assert.ThrowsAsync<ApiErrorException>(() =>
            service.Create(new(id, "Legacy item", DueDate: date, Kind: kind), default)
        );
        var update = await Assert.ThrowsAsync<ApiErrorException>(() =>
            service.Update(id, new(id, "Legacy item", DueDate: date, Kind: kind, Version: 1), default)
        );

        Assert.Equal("invalid_item", create.Message);
        Assert.Equal("invalid_item", update.Message);
    }

    [Theory]
    [InlineData("note")]
    [InlineData("event")]
    public void EncryptedContentRemainsCompatibleWithPreviouslyStoredItems(string kind)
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
            kind,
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
