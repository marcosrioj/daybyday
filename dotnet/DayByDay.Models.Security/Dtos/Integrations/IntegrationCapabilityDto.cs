namespace DayByDay.Models.Security.Dtos.Integrations;

// What the provider can be used for: tasks, calendar, mail or mail_manage. Granted says whether the user allowed it.
public sealed record IntegrationCapabilityDto(string Id, bool Granted);
