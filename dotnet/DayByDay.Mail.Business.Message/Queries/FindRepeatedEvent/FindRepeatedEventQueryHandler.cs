using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using MediatR;

namespace DayByDay.Mail.Business.Message.Queries.FindRepeatedEvent;

// The calendar also holds what the provider added by itself, such as an invitation or a booking.
internal sealed class FindRepeatedEventQueryHandler(ICalendarService calendar)
    : IRequestHandler<FindRepeatedEventQuery, string?>
{
    public async Task<string?> Handle(FindRepeatedEventQuery query, CancellationToken ct)
    {
        var (draft, day, link) = query;
        var page = await calendar.Search(new(day, day.AddDays(1), draft.Zone, Limit: RepeatedMail.Page), ct);
        return page
            .Events.FirstOrDefault(item =>
                draft.StartUtc is { } start
                    ? item.StartUtc == start
                        && (
                            RepeatedMail.Links(item.Description, link)
                            || TitleMatch.Overlap(item.Title, draft.Title) >= RepeatedMail.Related
                        )
                    // An email that gives only the day repeats an event of that day, with or without a time.
                    : (item.StartUtc != null || item.DueDate == day)
                        && TitleMatch.Score(item.Title, draft.Title) >= TitleMatch.Close
            )
            ?.Id;
    }
}
