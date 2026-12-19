using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Sync;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.ConfigureMail;

internal sealed class ConfigureMailCommandHandler(MailStore store)
    : IRequestHandler<ConfigureMailCommand, bool>
{
    public Task<bool> Handle(ConfigureMailCommand command, CancellationToken ct)
    {
        var request = command.Request;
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
