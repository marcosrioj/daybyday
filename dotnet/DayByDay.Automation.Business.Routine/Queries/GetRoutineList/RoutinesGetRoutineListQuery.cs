using DayByDay.Models.Automation.Dtos.Routine;
using MediatR;

namespace DayByDay.Automation.Business.Routine.Queries.GetRoutineList;

public sealed class RoutinesGetRoutineListQuery : IRequest<RoutineDto[]> { }
