using DayByDay.Models.Security.Dtos.Admin;
using MediatR;

namespace DayByDay.Security.Business.Session.Admin.Queries.GetAdminOverview;

internal sealed record GetAdminOverviewQuery : IRequest<AdminOverviewDto>;
