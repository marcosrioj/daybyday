using DayByDay.Models.Security.Dtos.Admin;
using MediatR;

namespace DayByDay.Security.Business.Session.Admin.Queries.GetVariables;

internal sealed record GetVariablesQuery : IRequest<VariablePageDto>;
