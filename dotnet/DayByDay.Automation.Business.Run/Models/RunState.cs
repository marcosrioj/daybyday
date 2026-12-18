namespace DayByDay.Automation.Business.Run.Models;

internal sealed record RunState(Guid Id, string Status, Ticket Ticket, Outcome? Result);
