using DayByDay.Models.Planning.Dtos.Planner;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetRecordVersions;

internal sealed record GetRecordVersionsQuery(string Kind, string? RecordId, int Offset, int Limit)
    : IRequest<RecordVersionPageDto>;
