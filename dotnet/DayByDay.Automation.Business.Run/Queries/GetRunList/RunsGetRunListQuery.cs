using DayByDay.Models.Automation.Dtos.Run;
using MediatR;

namespace DayByDay.Automation.Business.Run.Queries.GetRunList;

public sealed class RunsGetRunListQuery : IRequest<RunDto[]> { }
