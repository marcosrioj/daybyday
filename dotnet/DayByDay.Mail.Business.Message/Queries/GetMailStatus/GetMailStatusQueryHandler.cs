using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.Sync;
using DayByDay.Models.Mail.Dtos.Mail;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Mail.Business.Message.Queries.GetMailStatus;

internal sealed class GetMailStatusQueryHandler(
    IGoogleMailCredentials credentials,
    MailStore store,
    MailInstallation installation,
    ICurrentUser user,
    MailEndpoint endpoint,
    TimeProvider clock
) : IRequestHandler<GetMailStatusQuery, MailStatusDto>
{
    public Task<MailStatusDto> Handle(GetMailStatusQuery query, CancellationToken ct)
    {
        var account = credentials.Account();
        var state = store.Read();
        var owner = UserRoles.IsOwner(user.UserId);
        var watching =
            state.WatchEmail != null
            && state.HistoryId != null
            && state.WatchExpiresUtc > clock.GetUtcNow()
            && string.Equals(state.WatchEmail, account, StringComparison.OrdinalIgnoreCase);
        return Task.FromResult(
            new MailStatusDto(
                account != null,
                account,
                installation.PushReady(endpoint),
                // The push address names the owner's public hostname, so a member never receives it.
                owner ? endpoint.Push : null,
                owner ? state.Topic : null,
                owner ? state.Subscription : null,
                owner ? state.ServiceAccount : null,
                watching,
                state.WatchExpiresUtc,
                state.TriageEnabled,
                state.TaskListId,
                state.Zone,
                state.LastSyncUtc,
                state.LastChecked,
                state.LastSkipped,
                state.LastIgnored,
                state.LastCreated,
                state.LastFailed,
                state.LastError,
                state
                    .Failures.Select(failure => new MailFailureDto(
                        failure.MessageId,
                        failure.FailedUtc,
                        failure.Code
                    ))
                    .ToArray(),
                account != null && credentials.CanModify()
            )
        );
    }
}
