using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetOperationRecords;

internal sealed record GetOperationRecordsQuery(Guid OperationId) : IRequest<string[]>;
