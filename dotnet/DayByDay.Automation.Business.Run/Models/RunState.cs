namespace DayByDay.Automation.Business.Run.Models;

internal sealed record RunState(string Status, Ticket Ticket, Outcome? Result);
