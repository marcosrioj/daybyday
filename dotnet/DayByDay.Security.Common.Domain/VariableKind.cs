namespace DayByDay.Security.Common.Domain;

// How a variable's value is written and checked. A flag is 1 or 0, a count is a whole number inside the variable's
// range, an address is an https URL and a name matches the variable's pattern. The last two may be empty, which means
// none.
public enum VariableKind
{
    Flag,
    Count,
    Address,
    Name,
}
