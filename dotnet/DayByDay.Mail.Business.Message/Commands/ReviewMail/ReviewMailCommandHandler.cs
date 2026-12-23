using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.Commands.SyncMailbox;
using DayByDay.Mail.Business.Message.Sync;
using DayByDay.Security.Business.Session.Integrations.Abstractions;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Mail.Business.Message.Commands.ReviewMail;

// The work runs in a scope that acts as the user who connected that mailbox, so their own mailbox, task list and activity
// are used and nobody else's.
internal sealed class ReviewMailCommandHandler(
    IIntegrationVault vault,
    MailGate gate,
    IServiceScopeFactory scopes,
    IUserWork? work = null
) : IRequestHandler<ReviewMailCommand, bool>
{
    public async Task<bool> Handle(ReviewMailCommand command, CancellationToken ct)
    {
        var notice = command.Notice;
        foreach (var user in await vault.FindByEmail(notice.Provider, notice.Email.ToLowerInvariant(), ct))
        {
            await Review(notice, user, ct);
        }
        return true;
    }

    private async Task Review(MailNotice notice, Guid user, CancellationToken ct)
    {
        // The window holds a lease for its user, so a restore of that user waits for it and stops it, and a notice that
        // arrives during the restore is refused and delivered again.
        using var lease = work?.Enter(user);
        var window = gate.For(user);
        if (!await window.WaitAsync(TimeSpan.FromSeconds(2), ct))
        {
            throw new ApiErrorException("mail_sync_busy", 503);
        }
        try
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct, lease?.Paused ?? default);
            using var scope = scopes.CreateScope();
            scope.ServiceProvider.GetRequiredService<ActingUser>().Id = user;
            await scope
                .ServiceProvider.GetRequiredService<ISender>()
                .Send(new SyncMailboxCommand(notice), stop.Token);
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
}
