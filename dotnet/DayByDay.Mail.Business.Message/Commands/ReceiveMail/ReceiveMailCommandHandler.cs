using System.Text;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Mail.Business.Message.Sync;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace DayByDay.Mail.Business.Message.Commands.ReceiveMail;

// Verify a Pub/Sub notification against the installation's push settings, then work out whose mailbox it is for.
// The owner's mailbox is handled here. A member's is handled in a scope that acts as that member, so their
// own Gmail grant, OpenAI key, task list and activity are used and nobody else's.
internal sealed class ReceiveMailCommandHandler(
    PushToken token,
    MailInstallation installation,
    MailEndpoint endpoint,
    MailGate gate,
    MailPushSync owner,
    MailMailboxes mailboxes,
    IServiceScopeFactory scopes,
    IUserWork? work = null
) : IRequestHandler<ReceiveMailCommand, bool>
{
    internal static readonly TimeSpan Budget = MailPushSync.Budget;

    public async Task<bool> Handle(ReceiveMailCommand command, CancellationToken ct)
    {
        var settings = installation.Read();
        if (
            endpoint.Push is not { } audience
            || settings.ServiceAccount == null
            || settings.Subscription == null
        )
        {
            throw ApiErrorException.Denied;
        }
        await token.Verify(command.Authorization, audience, settings.ServiceAccount, ct);
        if (command.Request.Subscription != settings.Subscription)
        {
            throw new ApiErrorException("invalid_origin", 403);
        }
        // Acknowledge malformed or foreign notifications so Pub/Sub does not repeat them.
        if (Read(command.Request.Message.Data) is not { } notice)
        {
            return true;
        }
        // The mailbox decides whose window this is. A notice for an address nobody watches is acknowledged without work.
        var isOwner =
            owner.Current() is { WatchEmail: { } watched }
            && watched.Equals(notice.EmailAddress, StringComparison.OrdinalIgnoreCase);
        var user = isOwner ? OwnerUser.OwnerId : mailboxes.Find(notice.EmailAddress);
        if (user is not { } who)
        {
            return true;
        }
        // The window holds a lease for its user, so a restore of that user waits for it and stops it, and a notice that
        // arrives during the restore is refused and delivered again.
        using var lease = work?.Enter(who);
        var window = gate.For(who);
        if (!await window.WaitAsync(TimeSpan.FromSeconds(2), ct))
        {
            throw new ApiErrorException("mail_sync_busy", 503);
        }
        try
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct, lease?.Paused ?? default);
            return isOwner ? await owner.Run(notice, stop.Token) : await Member(notice, who, stop.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ApiErrorException("backup_busy", 503);
        }
        finally
        {
            window.Release();
        }
    }

    private async Task<bool> Member(MailNotice notice, Guid user, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        if (scope.ServiceProvider.GetService<ActingUser>() is not { } acting)
        {
            return true;
        }
        acting.Id = user;
        return await scope.ServiceProvider.GetRequiredService<MailPushSync>().Run(notice, ct);
    }

    private static MailNotice? Read(string data)
    {
        try
        {
            if (data.Length > 4096)
            {
                return null;
            }
            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(data);
            }
            catch (FormatException)
            {
                bytes = Base64UrlEncoder.DecodeBytes(data);
            }
            using var document = JsonDocument.Parse(Encoding.UTF8.GetString(bytes));
            var root = document.RootElement;
            var email = root.GetProperty("emailAddress").GetString();
            var history = root.GetProperty("historyId");
            var value =
                history.ValueKind == JsonValueKind.Number
                    ? history.GetUInt64()
                    : ulong.Parse(
                        history.GetString() ?? "",
                        System.Globalization.CultureInfo.InvariantCulture
                    );
            return email is { Length: > 3 and <= 320 } ? new MailNotice(email, value) : null;
        }
        catch (Exception error)
            when (error
                    is FormatException
                        or JsonException
                        or KeyNotFoundException
                        or InvalidOperationException
                        or OverflowException
                        or ArgumentException
            )
        {
            return null;
        }
    }
}
