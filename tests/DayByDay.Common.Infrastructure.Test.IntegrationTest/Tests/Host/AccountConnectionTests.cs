using System.Text.Json;
using System.Text.RegularExpressions;
using DayByDay.Api.Host.Google;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.Integrations;
using DayByDay.Security.Business.Session.Integrations.Abstractions;
using DayByDay.Security.Business.Session.Integrations.Commands.BeginConsent;
using DayByDay.Security.Business.Session.Integrations.Commands.CompleteConsent;
using DayByDay.Security.Business.Session.Integrations.Commands.DisconnectIntegration;
using DayByDay.Security.Business.Session.Users.Commands.SignInUser;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

// Signing in and connecting an account through the real flow and the real Google provider. Google itself is a fixture
// and every grant stays in the vault, so nothing leaves the machine.
public sealed class AccountConnectionTests : IDisposable
{
    private const string Local = "https://localhost:7443";
    private const string Remote = "https://web.example.test";
    private const string Today = "/#/today";
    private static readonly Guid User = Guid.NewGuid();
    private readonly Clock clock = new();
    private readonly GoogleFixture google = new();
    private readonly MemoryVault vault = new();
    private readonly FakeDirectory directory = new();
    private readonly GoogleAccount account;
    private readonly AccountProviders providers;
    private readonly Flow flow;

    public AccountConnectionTests()
    {
        account = google.Account(clock);
        providers = new([account, new OtherProvider()]);
        flow = new(providers, clock, directory, vault);
    }

    // Refuses a request that has no user, as the browser session does.
    private sealed class Person : ICurrentUser
    {
        public Guid? Id { get; set; }

        public Guid UserId => Id ?? throw ApiErrorException.Denied;
    }

    // The handlers of a server, for the user who sends the request.
    private sealed class Flow : IDisposable
    {
        private readonly Person user = new();
        private readonly ServiceProvider services;

        public Flow(AccountProviders providers, Clock clock, FakeDirectory directory, MemoryVault vault) =>
            services = new ServiceCollection()
                .AddMediatR(config =>
                    config.RegisterServicesFromAssemblyContaining<BeginConsentCommandHandler>()
                )
                .AddSingleton(providers)
                .AddSingleton<ConsentAttempts>()
                .AddSingleton<TimeProvider>(clock)
                .AddSingleton<IIntegrationVault>(vault)
                .AddSingleton<ICurrentUser>(user)
                .AddSingleton<IRequestHandler<SignInUserCommand, Guid>>(directory)
                .BuildServiceProvider();

        public Task<string> Begin(
            string provider,
            ConsentPurpose purpose,
            string browser,
            string origin,
            string? returnTo,
            Guid? person
        ) => Send(new BeginConsentCommand(provider, purpose, browser, origin, returnTo), person);

        public Task<ConsentResult> Complete(
            string provider,
            string browser,
            string origin,
            string state,
            string code
        ) => Send(new CompleteConsentCommand(provider, browser, origin, state, code), null);

        public Task<bool> Disconnect(Guid person, string provider) =>
            Send(new DisconnectIntegrationCommand(provider), person);

        private async Task<T> Send<T>(IRequest<T> request, Guid? person)
        {
            user.Id = person;
            await using var scope = services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<ISender>().Send(request);
        }

        public void Dispose() => services.Dispose();
    }

    // A second provider that only connects accounts. The flow treats it like any other.
    private sealed class OtherProvider : IAccountProvider
    {
        public string Id => "other";
        public string Name => "Other";
        public bool Configured => true;
        public bool SignIn => false;
        public string[] Capabilities => [Security.Common.Domain.Capabilities.Mail];

        public string Authorize(ConsentAttempt attempt) =>
            "https://other.example.test/?state=" + attempt.State;

        public Task<ProviderAccount> Exchange(ConsentAttempt attempt, string code, CancellationToken ct) =>
            Task.FromResult(
                new ProviderAccount(
                    "other-1",
                    "me@other.example.test",
                    new(Id, "other-1", "me@other.example.test", "client", "refresh", Capabilities)
                )
            );

        public Task<ProviderToken?> Refresh(IntegrationGrant grant, CancellationToken ct) =>
            Task.FromResult<ProviderToken?>(new("other-access", TimeSpan.FromHours(1)));
    }

    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset now = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => now;

        public void Advance(TimeSpan elapsed) => now += elapsed;
    }

    private IntegrationGrant? Grant => vault.Peek(User, "google");

    private async Task<string> Connect(Guid? user = null)
    {
        var url = await flow.Begin("google", ConsentPurpose.Connect, "browser", Local, null, user ?? User);
        return google.Record(url, Local);
    }

    private async Task<string> Login(string origin = Local, string? returnTo = null)
    {
        var url = await flow.Begin("google", ConsentPurpose.SignIn, "browser", origin, returnTo, null);
        Assert.DoesNotContain("questions", url);
        return google.Record(url, origin, login: true);
    }

    private Task<ConsentResult> Complete(string state, string browser = "browser", string origin = Local) =>
        flow.Complete("google", browser, origin, state, state);

    private async Task Denied(string state, string browser = "browser")
    {
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => Complete(state, browser));
        Assert.Equal("consent_invalid", error.Message);
    }

    [Fact]
    public async Task AProviderNeedsAClientAndAPurposeItSupports()
    {
        using var bare = new GoogleAccount(null, clock, new HttpClient(google, false));
        using var empty = new Flow(new([bare]), clock, directory, vault);
        foreach (var purpose in Enum.GetValues<ConsentPurpose>())
        {
            var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
                empty.Begin("google", purpose, "browser", Local, null, User)
            );
            Assert.Equal(("provider_not_configured", 409), (error.Message, error.Status));
            var unknown = await Assert.ThrowsAsync<ApiErrorException>(() =>
                flow.Begin("missing", purpose, "browser", Local, null, User)
            );
            Assert.Equal(("provider_unknown", 404), (unknown.Message, unknown.Status));
        }
        // A provider that only connects accounts is not a way to sign in.
        var refused = await Assert.ThrowsAsync<ApiErrorException>(() =>
            flow.Begin("other", ConsentPurpose.SignIn, "browser", Local, null, null)
        );
        Assert.Equal("provider_unknown", refused.Message);
        Assert.Equal(0, google.Exchanges);
    }

    [Theory]
    [InlineData("other-client", "secret")]
    [InlineData(GoogleFixture.Client, "secret with spaces")]
    [InlineData(GoogleFixture.Client, "")]
    [InlineData(null, null)]
    public void OnlyAGoogleWebClientWithASecretIsAClient(string? id, string? secret) =>
        Assert.Null(GoogleClient.Parse(id, secret));

    [Fact]
    public void TheClientIsTrimmedAndNeverPrintsItsSecret()
    {
        var client = GoogleClient.Parse($" {GoogleFixture.Client} ", " fixture-secret\n")!;
        Assert.Equal(GoogleFixture.Client, client.Id);
        Assert.Equal("fixture-secret", client.Secret);
        Assert.DoesNotContain("fixture-secret", client.ToString());
    }

    [Fact]
    public async Task ASecondProviderConnectsThroughTheSameFlowBesideTheFirst()
    {
        await Complete(await Connect());
        var url = await flow.Begin("other", ConsentPurpose.Connect, "browser", Local, null, User);
        var state = url[(url.IndexOf('=') + 1)..];
        // The callback names the provider, so one provider's answer never completes another's attempt.
        await Denied(state);
        var done = await flow.Complete("other", "browser", Local, state, "code");
        Assert.Equal(ConsentRules.Connected, done.Destination);
        Assert.Equal("fixture-refresh", Grant!.RefreshToken);
        Assert.Equal("refresh", vault.Peek(User, "other")!.RefreshToken);
        var tokens = new ProviderTokens(vault, providers, clock);
        Assert.Equal("fixture-access", await tokens.Get(User, "google", default));
        Assert.Equal("other-access", await tokens.Get(User, "other", default));
        Assert.Null(await tokens.Get(User, "missing", default));
    }

    [Theory]
    [InlineData("", false, false)]
    [InlineData(GoogleFixture.SendScope, false, false)]
    [InlineData(GoogleFixture.ModifyScope, false, false)]
    [InlineData(GoogleFixture.MailScopes, true, false)]
    [InlineData(GoogleFixture.ManagedMailScopes, true, true)]
    public async Task MailIsOptionalAndManagingItNeedsReadingAndSending(
        string mail,
        bool allowed,
        bool manage
    )
    {
        google.Mail = mail;
        await Complete(await Connect());
        Assert.True(Grant!.Allows(Capabilities.Tasks));
        Assert.True(Grant.Allows(Capabilities.Calendar));
        Assert.Equal(allowed, Grant.Allows(Capabilities.Mail));
        Assert.Equal(manage, Grant.Allows(Capabilities.MailManage));
    }

    [Fact]
    public async Task AVerifiedConnectionIsKeptOnlyInTheVaultAndEachAttemptWorksOnce()
    {
        var state = await Connect();
        Assert.Null(Grant);
        await Denied(state, "other-browser");
        await Denied("wrong");
        Assert.Equal(0, google.Exchanges);
        var done = await Complete(state);
        Assert.Equal((ConsentRules.Connected, null), (done.Destination, done.UserId));
        await Denied(state);
        Assert.Equal(1, google.Exchanges);
        Assert.Equal(
            ("google", GoogleFixture.Subject, GoogleFixture.Email, GoogleFixture.Client, "fixture-refresh"),
            (Grant!.Provider, Grant.Subject, Grant.Email, Grant.ClientId, Grant.RefreshToken)
        );
        Assert.DoesNotContain("fixture-secret", JsonSerializer.Serialize(Grant));
    }

    [Fact]
    public async Task AnyGoogleAccountCanBeConnectedAndConnectingAnotherReplacesIt()
    {
        // The account does not have to be the one the person signed in with.
        await Complete(await Connect());
        google.PersonSubject = "second-id";
        google.PersonEmail = "Person@Company.example";
        await Complete(await Connect());
        Assert.Equal(("second-id", "person@company.example"), (Grant!.Subject, Grant.Email));
    }

    [Fact]
    public async Task AnAccountConnectedByOneUserIsRefusedForAnotherWithTheReason()
    {
        await Complete(await Connect());
        var other = Guid.NewGuid();
        var error = await Assert.ThrowsAsync<ApiErrorException>(async () =>
            await Complete(await Connect(other))
        );
        Assert.Equal(("integration_in_use", 409), (error.Message, error.Status));
        Assert.Null(vault.Peek(other, "google"));
        Assert.NotNull(Grant);
    }

    [Fact]
    public async Task ExpiryAndCancellationAffectOnlyTheIndividualAttempt()
    {
        var expired = await Connect();
        clock.Advance(TimeSpan.FromMinutes(5));
        await Denied(expired);
        var independent = await Connect();
        var cancelled = await Connect();
        // The person declined, so the provider sent no code.
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            flow.Complete("google", "browser", Local, cancelled, "")
        );
        await Denied(cancelled);
        Assert.Equal(0, google.Exchanges);
        Assert.Equal(ConsentRules.Connected, (await Complete(independent)).Destination);
    }

    [Fact]
    public async Task ADisconnectWinsOverAnAttemptThatIsOpenOrFinishing()
    {
        var other = await Connect(Guid.NewGuid());
        var open = await Connect();
        await flow.Disconnect(User, "google");
        await Denied(open);
        Assert.Equal(0, google.Exchanges);

        var finishing = await Connect();
        google.BeforeResponse = () => flow.Disconnect(User, "google");
        await Denied(finishing);
        Assert.Equal(1, google.Exchanges);
        Assert.Null(Grant);

        // Another user's attempt is not touched.
        google.BeforeResponse = null;
        Assert.Equal(ConsentRules.Connected, (await Complete(other)).Destination);
    }

    [Theory]
    [InlineData("signature")]
    [InlineData("issuer")]
    [InlineData("audience")]
    [InlineData("presenter")]
    [InlineData("expired")]
    [InlineData("missing-subject")]
    [InlineData("nonce")]
    [InlineData("unverified")]
    [InlineData("provider-error")]
    public async Task AnUnprovenIdentityNeitherSignsInNorConnects(string error)
    {
        google.Error = error;
        foreach (var state in new[] { await Login(), await Connect() })
        {
            await Denied(state);
            await Denied(state);
        }
        Assert.Equal(2, google.Exchanges);
        Assert.Null(Grant);
        Assert.Equal(0, directory.Count);
    }

    [Theory]
    [InlineData("missing-refresh")]
    [InlineData("missing-scope")]
    public async Task AnIncompleteConsentKeepsTheAccountThatWasConnected(string error)
    {
        google.Error = error;
        await Denied(await Connect());
        Assert.Null(Grant);
        google.Error = null;
        await Complete(await Connect());
        var saved = JsonSerializer.Serialize(Grant);
        google.Error = error;
        await Denied(await Connect());
        Assert.Equal(saved, JsonSerializer.Serialize(Grant));
        // Signing in asks for no access, so neither matters there.
        Assert.NotNull((await Complete(await Login())).UserId);
    }

    [Fact]
    public async Task ASignInChecksTheExactOriginAndSaysWhoThePersonIs()
    {
        var state = await Login(Remote, "/#/questions/42");
        await Denied(state);
        Assert.Equal(0, google.Exchanges);
        var done = await Complete(state, origin: Remote);
        Assert.Equal("/#/questions/42", done.Destination);
        await Assert.ThrowsAsync<ApiErrorException>(() => Complete(state, origin: Remote));

        // The same account is the same user again. Another account is another user.
        var again = await Complete(await Login());
        Assert.Equal((Today, done.UserId), (again.Destination, again.UserId));
        google.PersonSubject = "someone-else";
        google.PersonEmail = "else@example.test";
        Assert.NotEqual(done.UserId, (await Complete(await Login())).UserId);
        Assert.Null(vault.Peek(done.UserId!.Value, "google"));
    }

    [Fact]
    public async Task ANewcomerIsRefusedWhileSignUpIsClosed()
    {
        var closed = new FakeDirectory(signupOpen: false);
        var known = closed.Add(GoogleFixture.Subject, GoogleFixture.Email);
        using var strict = new Flow(providers, clock, closed, vault);
        async Task<ConsentResult> SignIn()
        {
            var url = await strict.Begin("google", ConsentPurpose.SignIn, "browser", Local, null, null);
            var state = google.Record(url, Local, login: true);
            return await strict.Complete("google", "browser", Local, state, state);
        }
        Assert.Equal(known, (await SignIn()).UserId);
        google.PersonSubject = "newcomer";
        var error = await Assert.ThrowsAsync<ApiErrorException>(SignIn);
        Assert.Equal("consent_invalid", error.Message);
    }

    [Fact]
    public async Task AnExpiredGrantNeverBlocksSigningIn()
    {
        await Complete(await Connect());
        google.Error = "expired-grant";
        var expired = await Assert.ThrowsAsync<ApiErrorException>(() =>
            new ProviderTokens(vault, providers, clock).Get(User, "google", default).AsTask()
        );
        Assert.Equal("provider_reconnect", expired.Message);
        Assert.Equal(Today, (await Complete(await Login())).Destination);
    }

    // Signing in goes back to the page the person was on, so the server has to know every page of the web app.
    [Fact]
    public async Task SignInReturnsToEveryPageOfTheWebApp()
    {
        var source = await File.ReadAllTextAsync(
            Path.Combine(ArchitectureTests.Root, "apps/web/src/shared/constants/app.ts")
        );
        var list = Regex.Match(source, @"export const pages = \[([^\]]+)\]").Groups[1].Value;
        var pages = Regex.Matches(list, "\"([a-z]+)\"").Select(match => match.Groups[1].Value).ToArray();
        Assert.Contains("admin", pages);
        foreach (var page in pages)
        {
            var destination = $"/#/{page}/sample";
            Assert.Equal(destination, (await Complete(await Login(Local, destination))).Destination);
        }
    }

    [Theory]
    [InlineData("https://example.test/")]
    [InlineData("//example.test/")]
    [InlineData("/api/session")]
    [InlineData("/#//example.test")]
    [InlineData("/#/today\\escape")]
    [InlineData("/#/today\r\nLocation: https://example.test/")]
    [InlineData("/#/today%0D%0A")]
    [InlineData("/#/not-a-page")]
    public Task ASignInRejectsUnsafeReturnDestinations(string destination) =>
        Assert.ThrowsAsync<ApiErrorException>(() => Login(Local, destination));

    [Theory]
    [InlineData("http://localhost:7443")]
    [InlineData("https://localhost:7443/")]
    [InlineData("https://name@localhost:7443")]
    [InlineData("not an address")]
    public async Task AnAttemptNeedsAPlainHttpsOriginABrowserAndAUserToConnect(string origin)
    {
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            flow.Begin("google", ConsentPurpose.SignIn, "browser", origin, null, null)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            flow.Begin("google", ConsentPurpose.SignIn, "", Local, null, null)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            flow.Begin("google", ConsentPurpose.Connect, "browser", Local, null, null)
        );
    }

    public void Dispose()
    {
        flow.Dispose();
        account.Dispose();
        google.Dispose();
    }
}
