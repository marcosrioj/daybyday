namespace DayByDay.Security.Common.Domain;

// How a variable's value is written and checked. A flag is 1 or 0, a count is a whole number inside the variable's range
// and an address is an https URL (or empty, which means none).
public enum VariableKind
{
    Flag,
    Count,
    Address,
}
