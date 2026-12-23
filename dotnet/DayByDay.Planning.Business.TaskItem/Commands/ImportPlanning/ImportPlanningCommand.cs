using DayByDay.Models.Planning.Dtos.Planner;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.ImportPlanning;

internal sealed record ImportPlanningCommand(bool DryRun) : IRequest<ImportReportDto>;
