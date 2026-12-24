using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using DayByDay.Api.Host.Extensions;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Common.Infrastructure.Storage.Memory;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Models.Knowledge.Dtos.Question;
using DayByDay.Models.Security.Dtos.Activity;
using DayByDay.Models.Security.Dtos.Encryption;
using DayByDay.Operations.Business.Backup.Abstractions;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Encryption.Abstractions;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Encryption;

// Every feature of the host over a database of its own, as an installation runs them, for as many users as a test needs.
internal sealed class EncryptionHarness : IAsyncDisposable
{
    private readonly ServiceProvider services;
    private readonly bool owner;

    private EncryptionHarness(
        IsolatedDatabase database,
        MemoryObjectStore store,
        TestClock clock,
        Action<IServiceCollection>? configure,
        bool owner
    )
    {
        this.owner = owner;
        Database = database;
        Store = store;
        Clock = clock;
        var collection = new ServiceCollection()
            .AddSingleton(database.Source)
            .AddSingleton<IObjectStore>(store);
        configure?.Invoke(collection);
        services = collection.AddFeatures().AddSingleton<TimeProvider>(clock).BuildServiceProvider();
    }

    public static async Task<EncryptionHarness> Start(
        PlanningDatabase database,
        Func<NpgsqlDataSource, Task>? earlier = null
    )
    {
        var clock = new TestClock(new DateTimeOffset(2026, 12, 24, 15, 0, 0, TimeSpan.Zero));
        return new(await database.Isolated(earlier), new MemoryObjectStore(clock), clock, null, true);
    }

    // The same database, files and time with other services, such as an installation with another installation key.
    public EncryptionHarness With(Action<IServiceCollection> configure) =>
        new(Database, Store, Clock, configure, false);

    public IsolatedDatabase Database { get; }
    public MemoryObjectStore Store { get; }
    public TestClock Clock { get; }

    public async ValueTask DisposeAsync()
    {
        await services.DisposeAsync();
        if (owner)
        {
            await Database.DisposeAsync();
        }
    }

    // A user as they sign up now, or one from before encryption.
    public Guid User(bool encrypted = true)
    {
        var id = Guid.NewGuid();
        PlanningDatabase.AddUser(Database.Source, id, encrypted);
        return id;
    }

    // One request of one user.
    public async Task<T> As<TService, T>(Guid user, Func<TService, Task<T>> act)
        where TService : notnull
    {
        using var scope = services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ActingUser>().Id = user;
        return await act(scope.ServiceProvider.GetRequiredService<TService>());
    }

    public Task<bool> ChangeKey(Guid user) =>
        As<IEncryptionService, bool>(user, service => service.ChangeKey(default));

    public Task<EncryptionDto> Status(Guid user) =>
        As<IEncryptionService, EncryptionDto>(user, service => service.Status(default));

    public Task<Guid> Ask(Guid user, string question, string? answer = null, params string[] tags) =>
        As<IQuestionService, Guid>(user, service =>
            service.Create(new(question, answer, tags), "mcp", default)
        );

    public Task<QuestionDto> Question(Guid user, Guid id) =>
        As<IQuestionService, QuestionDto>(user, service => service.Get(id, default));

    public Task<Guid> Backup(Guid user) => As<IBackupService, Guid>(user, service => service.Create(default));

    // The archive as the person downloads it.
    public Task<byte[]> Download(Guid user, Guid id) => As<IBackupService, byte[]>(user, async service =>
        {
            await using var content = (await service.Download(id, default)).Content;
            using var bytes = new MemoryStream();
            await content.CopyToAsync(bytes);
            return bytes.ToArray();
        });

    // The activity with its details and changes, as the page reads it.
    public async Task<string> ReadableActivity(Guid user) =>
        ToText(
            await As<IActivityService, ActivityPageDto>(user, service =>
                service.List(0, 100, null, null, null, null, default, includeChanges: true)
            )
        );

    // Everything this user reads, as the pages and the assistants read it.
    public async Task<string> Reads(Guid user)
    {
        var questions = await As<IQuestionService, QuestionPageDto>(user, service =>
            service.List(null, null, false, 0, 100, default, sort: "name")
        );
        var history = await As<IQuestionHistoryService, QuestionVersionPageDto>(user, service =>
            service.Versions(null, 0, 100, default)
        );
        return ToText(new { questions, history }) + await ReadableActivity(user);
    }

    private static string ToText<T>(T value) => JsonSerializer.Serialize(value, Readable);

    private static readonly JsonSerializerOptions Readable = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // Every text that the database holds of this user, exactly as it is stored.
    public async Task<string[]> Stored(Guid user)
    {
        await using var knowledge = PlanningDatabase.KnowledgeContext(Database.Source);
        knowledge.UserScope = user;
        await using var security = PlanningDatabase.SecurityContext(Database.Source);
        security.UserScope = user;
        QuestionEntry[] questions = await knowledge.Questions.OrderBy(row => row.Id).ToArrayAsync();
        QuestionVersionEntry[] versions = await knowledge
            .QuestionVersions.OrderBy(row => row.Id)
            .ToArrayAsync();
        ActivityEntry[] activity = await security.Activity.OrderBy(row => row.Id).ToArrayAsync();
        return questions
            .SelectMany(row => new[] { row.Question, row.Answer })
            .Concat(versions.SelectMany(row => new[] { row.BeforeJson, row.AfterJson }))
            .Concat(activity.SelectMany(row => new[] { row.Detail, row.ChangesJson }))
            .OfType<string>()
            .Where(text => text.Length > 0)
            .ToArray();
    }

    // Every stored archive as text.
    public async Task<string> Files()
    {
        var text = new StringBuilder();
        foreach (var item in await Store.List(BackupKeys.Root, default))
        {
            text.Append(Encoding.Latin1.GetString((await Store.Get(item.Key, default))!));
        }
        return text.ToString();
    }
}
