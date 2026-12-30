using DayByDay.Models.Planning.Dtos.Planner;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetSourceRecords;

internal sealed record GetSourceRecordsQuery(string Provider, string[] ExternalIds)
    : IRequest<SourceRecordDto[]>;
