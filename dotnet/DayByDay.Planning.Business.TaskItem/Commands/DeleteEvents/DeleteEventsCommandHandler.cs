using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Commands.DeleteEvent;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteEvents;

// Deletes each event on its own under one operation, so one undo brings the whole batch back.
internal sealed class DeleteEventsCommandHandler(ISender sender, OperationContext ops)
    : IRequestHandler<DeleteEventsCommand, CalendarBatchResultDto[]>
{
    public async Task<CalendarBatchResultDto[]> Handle(DeleteEventsCommand command, CancellationToken ct)
    {
        using var batch = ops.Begin();
        return await Batch.Each(
            command.Items,
            async (index, item) =>
            {
                var (id, etag) = item
                    ?? throw EventRules.Invalid("items", "An item needs an id and an etag.");
                await sender.Send(new DeleteEventCommand(id, etag), ct);
                return new CalendarBatchResultDto(index, id, true);
            },
            (index, item, error) => new(index, item?.Id, false, new(error.Code, error.Message, error.Details))
        );
    }
}
