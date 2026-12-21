using DayByDay.Models.Planning.Dtos.Checklist;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetChecklist;

internal sealed record GetChecklistQuery(string TaskId) : IRequest<ChecklistDto>;
