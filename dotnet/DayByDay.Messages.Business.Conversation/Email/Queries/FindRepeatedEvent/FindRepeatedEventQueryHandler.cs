using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Queries.FindRepeatedEvent;

// The calendar also holds what the provider added by itself, such as an invitation or a booking.
internal sealed class FindRepeatedEventQueryHandler(ICalendarService calendar)
    : IRequestHandler<FindRepeatedEventQuery, string?>
{
    public async Task<string?> Handle(FindRepeatedEventQuery query, CancellationToken ct)
    {
        var (title, day, start, zone, link) = query;
        var page = await calendar.Search(new(day, day.AddDays(1), zone, Limit: RepeatedEmail.Page), ct);
        return page
            .Events.FirstOrDefault(item =>
                start != null
                    ? item.StartUtc == start
                        && (
                            RepeatedEmail.Links(item.Description, link)
                            || TitleMatch.Overlap(item.Title, title) >= RepeatedEmail.Related
                        )
                    // An email that gives only the day repeats an event of that day, with or without a time.
                    : (item.StartUtc != null || item.DueDate == day)
                        && TitleMatch.Score(item.Title, title) >= TitleMatch.Close
            )
            ?.Id;
    }
}
