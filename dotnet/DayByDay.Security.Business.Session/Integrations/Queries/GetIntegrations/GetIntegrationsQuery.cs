using DayByDay.Models.Security.Dtos.Integrations;
using MediatR;

namespace DayByDay.Security.Business.Session.Integrations.Queries.GetIntegrations;

internal sealed record GetIntegrationsQuery : IRequest<IntegrationDto[]>;
