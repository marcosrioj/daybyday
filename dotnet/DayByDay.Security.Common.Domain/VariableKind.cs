namespace DayByDay.Security.Common.Domain;

// How a variable's value is written and checked. A flag is 1 or 0, a count is a whole number inside the variable's
// range, an address is an https URL, a name matches the variable's pattern and a choice is one of the variable's choices. An
// address or a name may be empty, which means none, unless the variable is required.
public enum VariableKind
{
    Flag,
    Count,
    Address,
    Name,
    Choice,
}
