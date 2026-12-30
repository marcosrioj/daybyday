using System.Text;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Gmail;
using DayByDay.Messages.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.ReceiveEmail;

// Gmail's notifications: verify that Pub/Sub sent this one for the subscription an admin set, then have the mailbox that it
// names looked at. The worker reads what changed, so a notification that comes twice or late changes nothing.
internal sealed class ReceiveEmailCommandHandler(
    IDbContextFactory<MessagesDbContext> factory,
    GmailPushToken token,
    GmailPush push,
    TimeProvider clock
) : IRequestHandler<ReceiveEmailCommand, bool>
{
    public async Task<bool> Handle(ReceiveEmailCommand command, CancellationToken ct)
    {
        if (
            push.Endpoint is not { } audience
            || push.ServiceAccount is not { } account
            || push.Subscription is not { } subscription
        )
        {
            throw ApiErrorException.Denied;
        }
        await token.Verify(command.Authorization, audience, account, ct);
        if (command.Request.Subscription != subscription)
        {
            throw new ApiErrorException("invalid_origin", 403);
        }
        // Acknowledge malformed or foreign notifications so Pub/Sub does not repeat them.
        if (Read(command.Request.Message.Data) is not { } address)
        {
            return true;
        }
        var now = clock.GetUtcNow();
        await using var db = await factory.CreateDbContextAsync(ct);
        // Several users can have the same mailbox. Each one has a position of their own.
        await db
            .Mailboxes.IgnoreQueryFilters()
            .Where(row =>
                row.Provider == GmailProvider.ProviderId
                && row.Address == address
                && row.Position != null
                && row.CheckUtc > now
            )
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.CheckUtc, now), ct);
        return true;
    }

    // The address of the mailbox, or null.
    private static string? Read(string data)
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
            return email is { Length: > 3 and <= 320 } ? email.Trim().ToLowerInvariant() : null;
        }
        catch (Exception error)
            when (error
                    is FormatException
                        or JsonException
                        or KeyNotFoundException
                        or InvalidOperationException
                        or ArgumentException
            )
        {
            return null;
        }
    }
}
