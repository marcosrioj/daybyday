namespace DayByDay.Models.Security.Dtos.Admin;

// One variable as Admin shows it. Kind is flag, count, address or name. Source says where Value comes from: database (an
// admin saved it), environment (the installation still sets it) or default. Min and Max bound a count.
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
    DateTimeOffset? UpdatedUtc
);
