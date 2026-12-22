namespace DayByDay.Models.Security.Dtos.Admin;

// The value to save. A flag is 1 or 0, a count is a whole number and an address is an https URL or empty.
public sealed record VariableValueDto(string Value);
