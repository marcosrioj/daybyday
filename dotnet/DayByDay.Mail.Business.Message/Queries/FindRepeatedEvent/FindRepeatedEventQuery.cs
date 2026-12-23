using DayByDay.Models.Planning.Dtos.Calendar;
using MediatR;

namespace DayByDay.Mail.Business.Message.Queries.FindRepeatedEvent;

// The ID of the event that a new email would repeat, or null.
internal sealed record FindRepeatedEventQuery(CalendarCreateRequestDto Draft, DateOnly Day, string Link)
    : IRequest<string?>;
