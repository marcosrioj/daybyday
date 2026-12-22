using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Assistant.Business.OpenAi.Extensions;
using DayByDay.Assistant.Business.OpenAi.Inference;
using DayByDay.Assistant.Business.OpenAi.Platform;
using DayByDay.Assistant.Business.OpenAi.Storage;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Models.Assistant.Constants;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.OpenAi;

// A member's OpenAI key and model choice are one encrypted row in the Security database. Everything here is synthetic
// and the provider is a fixture, so no request leaves the machine.
[Collection("planning")]
public sealed class MemberOpenAiKeyTests(PlanningDatabase database) : IDisposable
{
    private const string Key = "sk-proj-SYNTHETIC0000000000000000000wxyz";
    private const string Model = "gpt-9-sample";
    private readonly string keys = Directory.CreateTempSubdirectory().FullName;
    private readonly string files = Directory.CreateTempSubdirectory().FullName;
    private readonly Provider provider = new();
    private readonly List<IDisposable> disposables = [];

    public void Dispose()
    {
        foreach (var disposable in disposables)
        {
            disposable.Dispose();
        }
        Directory.Delete(keys, true);
        Directory.Delete(files, true);
    }

    private sealed class Provider : HttpMessageHandler
    {
        public string? LastAuthorization { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        )
        {
            LastAuthorization = request.Headers.Authorization?.ToString();
            return Task.FromResult(
                request.RequestUri!.AbsoluteUri switch
                {
                    "https://api.openai.com/v1/models" => new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = JsonContent.Create(
                            new
                            {
                                data = new object[]
                                {
                                    new { id = "gpt-4o-sample", created = 100 },
                                    new { id = Model, created = 200 },
                                },
                            }
                        ),
                    },
                    "https://api.openai.com/v1/responses" => new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(
                            "data: "
                                + JsonSerializer.Serialize(
                                    new
                                    {
                                        type = "response.completed",
                                        response = new
                                        {
                                            status = "completed",
                                            output = new[]
                                            {
                                                new
                                                {
                                                    type = "message",
                                                    role = "assistant",
                                                    content = new[]
                                                    {
                                                        new
                                                        {
                                                            type = "output_text",
                                                            text = """{"ok":true}""",
                                                        },
                                                    },
                                                },
                                            },
                                        },
                                    }
                                )
                                + "\n\n",
                            Encoding.UTF8,
                            "text/event-stream"
                        ),
                    },
                    _ => throw new InvalidOperationException("Unexpected provider request."),
                }
            );
        }
    }

    // A member's OpenAI service over the real database, the real vault and a key file in `folder`.
    private sealed record Rig(
        ServiceProvider Services,
        IOpenAiService OpenAi,
        IOpenAiKeyVault Vault,
        Guid Member,
        OpenAiFiles Files
    );

    private Rig Member(Guid? user = null, string? keyFolder = null, IOpenAiKeyVault? wrap = null)
    {
        var member = user ?? Guid.NewGuid();
        var clock = new TestClock(DateTimeOffset.UtcNow);
        var services = new ServiceCollection()
            .AddSingleton(database.Source!)
            .AddSingleton<TimeProvider>(clock)
            .AddSecurityPersistence()
            .AddSingleton<ICurrentUser>(new TestUser(member))
            .AddSingleton<IOpenAiKeyVault>(provider =>
                wrap
                ?? new OpenAiKeyVault(
                    new Lazy<IDbContextFactory<SecurityDbContext>>(
                        provider.GetRequiredService<IDbContextFactory<SecurityDbContext>>
                    ),
                    clock,
                    keyFolder ?? keys
                )
            )
            .AddOpenAiBusiness()
            .AddSingleton(provider => new OpenAiFiles(files, provider.GetRequiredService<IOpenAiKeyVault>()))
            .AddSingleton(_ => new PlatformCatalog(new HttpClient(this.provider, false)))
            .AddSingleton(_ => new OpenAiResponses(new HttpClient(this.provider, false)))
            .BuildServiceProvider();
        disposables.Add(services);
        return new Rig(
            services,
            services.CreateScope().ServiceProvider.GetRequiredService<IOpenAiService>(),
            services.GetRequiredService<IOpenAiKeyVault>(),
            member,
            services.GetRequiredService<OpenAiFiles>()
        );
    }

    private static readonly OpenAiPrompt Prompt = new(
        "Return JSON.",
        "Synthetic input.",
        "sample_schema",
        new JsonObject { ["type"] = "object" }
    );

    private async Task<byte[]?> Row(Guid user)
    {
        await using var db = PlanningDatabase.SecurityContext(database.Source!);
        return await db
            .OpenAiKeys.AsNoTracking()
            .Where(row => row.UserId == user)
            .Select(row => row.Payload)
            .SingleOrDefaultAsync();
    }

    private string LegacyFolder(Guid user) => Path.Combine(files, "users", user.ToString("N"));

    // Writes the two files a member had before the vault, owner-only like the private store makes them.
    private void WriteLegacyFiles(Guid user, string? key = Key)
    {
        var folder = LegacyFolder(user);
        Directory.CreateDirectory(folder);
        File.WriteAllText(
            Path.Combine(folder, "platform.json"),
            JsonSerializer.Serialize(
                new Dictionary<string, object?>
                {
                    ["Key"] = key,
                    ["Model"] = Model,
                    ["Effort"] = "low",
                    ["SavedUtc"] = DateTimeOffset.UtcNow,
                }
            )
        );
        File.WriteAllText(Path.Combine(folder, "openai.json"), """{"Provider":"platform"}""");
        if (!OperatingSystem.IsWindows())
        {
            foreach (var file in Directory.GetFiles(folder))
            {
                File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
        }
    }

    [PlanningFact]
    public async Task AMembersKeyAndModelAreEncryptedInTheDatabaseAndInNoFile()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var rig = Member();
        Assert.True(await rig.OpenAi.SavePlatformKey(new(Key), default));
        Assert.True(await rig.OpenAi.Configure(new(OpenAiProviders.Platform, Model, "low"), default));

        var stored = await Row(rig.Member);
        Assert.NotNull(stored);
        var text = Encoding.UTF8.GetString(stored);
        Assert.DoesNotContain(Key, text);
        Assert.DoesNotContain("SYNTHETIC", text);
        Assert.DoesNotContain(Model, text);
        Assert.DoesNotContain("platform", text);
        // No file anywhere under the OpenAI folder, and the key file is the only new private file.
        Assert.Empty(Directory.GetFileSystemEntries(files));
        Assert.Equal(
            UnixFileMode.UserRead | UnixFileMode.UserWrite,
            File.GetUnixFileMode(Path.Combine(keys, "user-grants.key"))
        );

        // It still works, and the browser sees only the hint of the key.
        var status = await rig.OpenAi.Status(default);
        Assert.Equal(("platform", true, "wxyz"), (status.Provider, status.Ready, status.Platform.KeyHint));
        Assert.DoesNotContain(Key, JsonSerializer.Serialize(status));
        Assert.Equal("""{"ok":true}""", await rig.OpenAi.Respond(Prompt, default));
        Assert.Equal("Bearer " + Key, provider.LastAuthorization);

        // A second write replaces the one row, and the owner never has one.
        Assert.True(
            await rig.OpenAi.Configure(new(OpenAiProviders.Platform, "gpt-4o-sample", null), default)
        );
        Assert.Equal("gpt-4o-sample", (await rig.OpenAi.Status(default)).Platform.Model);
        Assert.Null(await Row(OwnerUser.OwnerId));
        await using var db = PlanningDatabase.SecurityContext(database.Source!);
        Assert.Equal(1, await db.OpenAiKeys.CountAsync(row => row.UserId == rig.Member));
    }

    [PlanningFact]
    public async Task APayloadCopiedToAnotherRowOrFromTheGoogleTableDoesNotOpen()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var rig = Member();
        await rig.OpenAi.SavePlatformKey(new(Key), default);
        var payload = (await Row(rig.Member))!;

        // Another user's row that holds the same bytes opens as nothing: the associated user ID differs.
        var thief = Member();
        await using (var db = PlanningDatabase.SecurityContext(database.Source!))
        {
            db.OpenAiKeys.Add(
                new()
                {
                    UserId = thief.Member,
                    Payload = payload,
                    CreatedUtc = DateTimeOffset.UtcNow,
                    UpdatedUtc = DateTimeOffset.UtcNow,
                }
            );
            await db.SaveChangesAsync();
        }
        Assert.Null(thief.Vault.Read(thief.Member));
        var theirs = await thief.OpenAi.Status(default);
        Assert.False(theirs.Platform.Connected);
        var denied = await Assert.ThrowsAsync<ApiErrorException>(() =>
            thief.OpenAi.Models(OpenAiProviders.Platform, default)
        );
        Assert.Equal("openai_key_required", denied.Message);

        // A Google grant sealed for the same user does not open as an OpenAI key either: the purpose differs.
        var google = new GoogleGrantVault(
            new Lazy<IDbContextFactory<SecurityDbContext>>(
                rig.Services.GetRequiredService<IDbContextFactory<SecurityDbContext>>
            ),
            TimeProvider.System,
            keys
        );
        await google.Save(
            rig.Member,
            new()
            {
                RefreshToken = "fixture-refresh",
                Email = "member@example.test",
                Subject = "sub-fixture",
                ClientId = "client-fixture",
            },
            default
        );
        await using (var db = PlanningDatabase.SecurityContext(database.Source!))
        {
            var grant = await db.GoogleGrants.AsNoTracking().SingleAsync(row => row.UserId == rig.Member);
            await db
                .OpenAiKeys.Where(row => row.UserId == rig.Member)
                .ExecuteUpdateAsync(update => update.SetProperty(row => row.Payload, grant.Payload));
        }
        Assert.Null(rig.Vault.Read(rig.Member));
        await google.Remove(rig.Member, default);
        rig.Files.Remove(rig.Member);
        rig.Files.Remove(thief.Member);
    }

    [PlanningFact]
    public async Task AnEarlierPrivateFolderMovesIntoTheVaultOnTheFirstReadAndThenIsDeleted()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var rig = Member();
        WriteLegacyFiles(rig.Member);
        Assert.Null(await Row(rig.Member));

        var status = await rig.OpenAi.Status(default);
        Assert.Equal(("platform", true, "wxyz"), (status.Provider, status.Ready, status.Platform.KeyHint));
        Assert.Equal(Model, status.Platform.Model);

        // The row exists, holds everything the files held, hides the key and the files are gone.
        var stored = await Row(rig.Member);
        Assert.NotNull(stored);
        Assert.DoesNotContain(Key, Encoding.UTF8.GetString(stored));
        var document = JsonNode.Parse(rig.Vault.Read(rig.Member)!)!.AsObject();
        Assert.Equal(Key, document["platform.json"]!["Key"]!.GetValue<string>());
        Assert.Equal("platform", document["openai.json"]!["Provider"]!.GetValue<string>());
        Assert.False(Directory.Exists(LegacyFolder(rig.Member)));
        Assert.Equal("""{"ok":true}""", await rig.OpenAi.Respond(Prompt, default));
        Assert.Equal("Bearer " + Key, provider.LastAuthorization);

        // Reading again changes nothing.
        Assert.Equal(stored.Length, (await Row(rig.Member))!.Length);
        rig.Files.Remove(rig.Member);
    }

    [PlanningFact]
    public async Task WhenTheVaultCannotTakeTheCopyTheFilesStayAndAnswerAsBefore()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var failing = new MemoryKeyVault { FailWrites = true };
        var rig = Member(wrap: failing);
        WriteLegacyFiles(rig.Member);

        // The request is answered from the files, which stay exactly where they are.
        var status = await rig.OpenAi.Status(default);
        Assert.Equal(("platform", true, "wxyz"), (status.Provider, status.Ready, status.Platform.KeyHint));
        Assert.Equal("""{"ok":true}""", await rig.OpenAi.Respond(Prompt, default));
        Assert.Equal("Bearer " + Key, provider.LastAuthorization);
        Assert.True(File.Exists(Path.Combine(LegacyFolder(rig.Member), "platform.json")));
        Assert.False(failing.Has(rig.Member));

        // A new key is never written to a plaintext file while the vault is down.
        var before = File.ReadAllText(Path.Combine(LegacyFolder(rig.Member), "platform.json"));
        var refused = await Assert.ThrowsAsync<ApiErrorException>(() =>
            rig.OpenAi.SavePlatformKey(new(Key.Replace("wxyz", "abcd")), default)
        );
        Assert.Equal(("openai_storage_unavailable", 503), (refused.Message, refused.Status));
        Assert.Equal(before, File.ReadAllText(Path.Combine(LegacyFolder(rig.Member), "platform.json")));

        // Once the vault works, the next read moves them and deletes the files.
        failing.FailWrites = false;
        await rig.OpenAi.Status(default);
        Assert.True(failing.Has(rig.Member));
        Assert.False(Directory.Exists(LegacyFolder(rig.Member)));
        rig.Files.Remove(rig.Member);
    }

    [PlanningFact]
    public async Task AVaultThatCannotBeReadAnswersFromTheFilesAndNeverDeletesThem()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var vault = new MemoryKeyVault { FailReads = true };
        var rig = Member(wrap: vault);
        WriteLegacyFiles(rig.Member);
        Assert.True((await rig.OpenAi.Status(default)).Platform.Connected);
        Assert.True(File.Exists(Path.Combine(LegacyFolder(rig.Member), "platform.json")));
        Assert.False(vault.Has(rig.Member));

        // With no files and no readable vault the answer is the storage error, not an empty member.
        rig.Files.Remove(rig.Member);
        var gone = await Assert.ThrowsAsync<ApiErrorException>(() =>
            rig.OpenAi.Models(OpenAiProviders.Platform, default)
        );
        Assert.Equal("openai_storage_unavailable", gone.Message);
    }

    [PlanningFact]
    public async Task RemovingTheMemberDeletesTheRowAndAnyFileAndNothingOfTheOwner()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var rig = Member();
        var other = Member();
        await rig.OpenAi.SavePlatformKey(new(Key), default);
        await other.OpenAi.SavePlatformKey(new(Key), default);
        WriteLegacyFiles(rig.Member);
        Assert.NotNull(await Row(rig.Member));

        var eraser = new OpenAiEraser(rig.Files);
        await eraser.Erase(rig.Member, default);
        Assert.Null(await Row(rig.Member));
        Assert.False(Directory.Exists(LegacyFolder(rig.Member)));
        Assert.False((await rig.OpenAi.Status(default)).Platform.Connected);
        // Another member's row stays.
        Assert.NotNull(await Row(other.Member));

        // The Security eraser removes the row too, so an account removal needs no help from the OpenAI module.
        var security = new UserEraser(
            rig.Services.GetRequiredService<IDbContextFactory<SecurityDbContext>>()
        );
        await security.Erase(other.Member, default);
        Assert.Null(await Row(other.Member));
    }

    [PlanningFact]
    public async Task ADumpRestoredWithoutTheVaultKeyAsksForANewKey()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var member = Guid.NewGuid();
        var rig = Member(member);
        await rig.OpenAi.SavePlatformKey(new(Key), default);
        Assert.True((await rig.OpenAi.Status(default)).Platform.Connected);

        // The same database on a computer with a new key file: the row cannot be opened.
        var other = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var restored = Member(member, other);
            Assert.False((await restored.OpenAi.Status(default)).Platform.Connected);
            var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
                restored.OpenAi.Respond(Prompt, default)
            );
            Assert.Equal("openai_key_required", error.Message);

            // Entering the key again replaces the row. The model choice went with the old one, so it is chosen again.
            Assert.True(await restored.OpenAi.SavePlatformKey(new(Key), default));
            Assert.True((await restored.OpenAi.Status(default)).Platform.Connected);
            var model = await Assert.ThrowsAsync<ApiErrorException>(() =>
                restored.OpenAi.Respond(Prompt, default)
            );
            Assert.Equal("openai_model_required", model.Message);
            Assert.True(
                await restored.OpenAi.Configure(new(OpenAiProviders.Platform, Model, "low"), default)
            );
            Assert.Equal("""{"ok":true}""", await restored.OpenAi.Respond(Prompt, default));
            restored.Files.Remove(member);
        }
        finally
        {
            Directory.Delete(other, true);
        }
    }
}
