using DayByDay.Models.Planning.Dtos.Planner;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetRecords;

internal sealed record GetRecordsQuery(string[]? TaskIds, string[]? EventIds) : IRequest<RecordSummaryDto[]>;
