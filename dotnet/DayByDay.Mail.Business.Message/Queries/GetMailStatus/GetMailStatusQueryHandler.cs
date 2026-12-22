using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Sync;
using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Queries.GetMailStatus;

internal sealed class GetMailStatusQueryHandler(Mailboxes mailboxes, MailStore store, TimeProvider clock)
    : IRequestHandler<GetMailStatusQuery, MailStatusDto>
{
    public Task<MailStatusDto> Handle(GetMailStatusQuery query, CancellationToken ct)
    {
        var mailbox = mailboxes.Account();
        var state = store.Read();
        var watching =
            mailbox is var (provider, account)
            && state.Position != null
            && state.WatchExpiresUtc > clock.GetUtcNow()
            && state.Watches(provider.Id, account.Email);
        return Task.FromResult(
            new MailStatusDto(
                mailbox != null,
                mailbox?.Provider.Id,
                mailbox?.Account.Email,
                mailboxes.CanWatch,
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
                mailbox?.Account.CanManage == true
            )
        );
    }
}
