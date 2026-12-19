using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.Sync;
using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Queries.GetMailStatus;

internal sealed class GetMailStatusQueryHandler(
    IGoogleMailCredentials credentials,
    MailStore store,
    MailEndpoint endpoint,
    TimeProvider clock
) : IRequestHandler<GetMailStatusQuery, MailStatusDto>
{
    public Task<MailStatusDto> Handle(GetMailStatusQuery query, CancellationToken ct)
    {
        var account = credentials.Account();
        var state = store.Read();
        var watching =
            state.WatchEmail != null
            && state.HistoryId != null
            && state.WatchExpiresUtc > clock.GetUtcNow()
            && string.Equals(state.WatchEmail, account, StringComparison.OrdinalIgnoreCase);
        return Task.FromResult(
            new MailStatusDto(
                account != null,
                account,
                endpoint.Push != null
                    && state.Topic != null
                    && state.Subscription != null
                    && state.ServiceAccount != null,
                endpoint.Push,
                state.Topic,
                state.Subscription,
                state.ServiceAccount,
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
