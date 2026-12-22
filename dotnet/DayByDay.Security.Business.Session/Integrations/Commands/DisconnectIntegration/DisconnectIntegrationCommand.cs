using MediatR;

namespace DayByDay.Security.Business.Session.Integrations.Commands.DisconnectIntegration;

internal sealed record DisconnectIntegrationCommand(string Provider) : IRequest<bool>;
