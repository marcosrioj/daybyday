namespace DayByDay.Models.Security.Dtos.Admin;

// One variable as Admin shows it. Kind is flag, count, address, name or choice. Source says where Value comes from: database (an
// admin saved it), environment (the installation still sets it) or default. Min and Max bound a count. Choices lists
// what a choice accepts and is empty for the other kinds.
public sealed record VariableDto(
    string Name,
    string Group,
    string Kind,
    string Value,
    string Default,
    string Source,
    string Summary,
    int Min,
    int Max,
    IReadOnlyList<string> Choices,
    DateTimeOffset? UpdatedUtc
);
