namespace DayByDay.Security.Common.Persistence.Entities;

// One setting the owner saved in Admin. The catalogue of names, kinds and defaults lives in code (Variables), so a row only
// holds the value that replaces the environment variable of the same name. Deleting the row returns the setting to the
// environment or the built-in default. Variables belong to the installation, not to one user, so there is no user_id.
public sealed class VariableEntry
{
    public required string Name { get; set; }
    public required string Value { get; set; }
    public DateTimeOffset UpdatedUtc { get; set; }

    // The owner who saved it.
    public Guid UpdatedBy { get; set; }
}
