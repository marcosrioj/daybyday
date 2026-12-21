using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Sync;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.ConfigureMail;

// The owner sets the installation's Pub/Sub details. A member only chooses their own triage settings. Any push
// details a member sends are dropped, because their notifications arrive through the owner's topic.
internal sealed class ConfigureMailCommandHandler(MailStore store, ICurrentUser user)
    : IRequestHandler<ConfigureMailCommand, bool>
{
    public Task<bool> Handle(ConfigureMailCommand command, CancellationToken ct)
    {
        var owner = UserRoles.IsOwner(user.UserId);
        var request = owner
            ? command.Request
            : command.Request with
            {
                Topic = null,
                Subscription = null,
                ServiceAccount = null,
            };
        MailRules.Validate(request);
        ct.ThrowIfCancellationRequested();
        store.Update(state =>
            state with
            {
                Topic = request.Topic,
                Subscription = request.Subscription,
                ServiceAccount = request.ServiceAccount?.ToLowerInvariant(),
                TriageEnabled = request.TriageEnabled,
                TaskListId = request.TaskListId,
                Zone = request.Zone,
            }
        );
        return Task.FromResult(true);
    }
}
