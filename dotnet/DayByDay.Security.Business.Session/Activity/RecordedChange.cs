namespace DayByDay.Security.Business.Session.Activity;

// One change that a service made: its action, the records it changed and what is different in them.
internal sealed record RecordedChange(string Action, string[] Targets, int Fields, string ChangesJson);
