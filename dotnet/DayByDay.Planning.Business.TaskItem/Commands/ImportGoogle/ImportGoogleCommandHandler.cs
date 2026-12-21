using DayByDay.Planning.Business.TaskItem.Google;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.ImportGoogle;

internal sealed class ImportGoogleCommandHandler(
    GoogleTasks tasks,
    GoogleCalendar calendar,
    GoogleTaskOccurrences occurrences,
    ImportStore store,
    TimeProvider clock
) : IRequestHandler<ImportGoogleCommand, string>
{
    // Repeating tasks are only visible through scheduled dates, so a year ahead is read in windows of 62 days.
    private const int Windows = 6;
    private const int Window = 62;

    public async Task<string> Handle(ImportGoogleCommand request, CancellationToken ct)
    {
        var page = await tasks.List(ct);
        var events = page.Connected ? await calendar.ReadAll(ct) : null;
        ImportData? data = null;
        if (page.Connected)
        {
            var rows = new List<GoogleTaskOccurrences.ScheduledTask>();
            var start = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(-1);
            for (var index = 0; index < Windows; index++)
            {
                var from = start.AddDays(index * Window);
                if (await occurrences.ReadRange(from, from.AddDays(Window), ct) is not { } window)
                {
                    break;
                }
                rows.AddRange(window);
            }
            data = new(page.Lists, page.Tasks, rows, events ?? []);
        }
        var report = await store.Apply(data, request.DryRun, ct);
        return PlanningJson.Write(report);
    }
}
