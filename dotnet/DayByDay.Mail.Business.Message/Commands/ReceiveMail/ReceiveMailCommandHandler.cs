using System.Text;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.Commands.ReviewMail;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Mail.Business.Message.Sync;
using MediatR;
using Microsoft.IdentityModel.Tokens;

namespace DayByDay.Mail.Business.Message.Commands.ReceiveMail;

// Gmail's notifications: verify that Pub/Sub sent this one for the subscription an admin set, then review the mailbox
// it names. Another provider's notifications get a route and a command of their own and send the same ReviewMail.
internal sealed class ReceiveMailCommandHandler(PushToken token, GooglePush push, ISender sender)
    : IRequestHandler<ReceiveMailCommand, bool>
{
    public async Task<bool> Handle(ReceiveMailCommand command, CancellationToken ct)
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
        return Read(command.Request.Message.Data) is not { } notice
            || await sender.Send(new ReviewMailCommand(notice), ct);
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
            return email is { Length: > 3 and <= 320 }
                ? new MailNotice(GoogleMail.ProviderId, email, new GoogleMail.HistoryPosition(value).Text())
                : null;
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
