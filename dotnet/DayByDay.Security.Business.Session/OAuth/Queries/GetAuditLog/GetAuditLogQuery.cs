using DayByDay.Models.Security.Dtos.OAuth;
using MediatR;

namespace DayByDay.Security.Business.Session.OAuth.Queries.GetAuditLog;

internal sealed record GetAuditLogQuery : IRequest<OAuthAuditPageDto>;
