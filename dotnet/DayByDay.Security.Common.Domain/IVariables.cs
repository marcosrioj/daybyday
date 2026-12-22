namespace DayByDay.Security.Common.Domain;

// The value of each variable right now: the one the owner saved, else the environment variable of the same name, else the
// built-in default. A value that is not valid for its variable is ignored, so a typo never removes a limit. Reads are
// cheap and may be a few seconds old, and a saved change is visible at once in the process that saved it.
public interface IVariables
{
    string Get(string name);

    // Where the value came from: database, environment or default.
    string Source(string name);
}

public static class VariableReads
{
    public static bool Flag(this IVariables variables, string name) => variables.Get(name) == "1";

    public static int Count(this IVariables variables, string name) =>
        int.Parse(variables.Get(name), System.Globalization.CultureInfo.InvariantCulture);
}
