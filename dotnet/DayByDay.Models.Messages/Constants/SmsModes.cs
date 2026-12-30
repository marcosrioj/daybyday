namespace DayByDay.Models.Messages.Constants;

public static class SmsModes
{
    public const string Disabled = "disabled";

    // Everything works with synthetic numbers and no provider is contacted, not even for a verification.
    public const string Simulation = "simulation";
    public const string Live = "live";
}
