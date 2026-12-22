namespace DayByDay.Security.Common.Domain;

// Variables with no database: the environment, then the built-in defaults. A host without the Admin feature and most
// tests use it. The host replaces it with the database-backed version.
public sealed class EnvironmentVariables(Func<string, string?>? read = null) : IVariables
{
    private readonly Func<string, string?> environment = read ?? Environment.GetEnvironmentVariable;

    public static EnvironmentVariables Default { get; } = new();

    public string Get(string name) => Resolve(name).Value;

    public string Source(string name) => Resolve(name).Source;

    private (string Value, string Source) Resolve(string name)
    {
        var definition = Variables.Find(name)
            ?? throw new ArgumentException("Unknown variable.", nameof(name));
        var raw = environment(name);
        return !string.IsNullOrWhiteSpace(raw) && definition.Seed(raw) is { } seeded
            ? (seeded, "environment")
            : (definition.Default, "default");
    }
}
