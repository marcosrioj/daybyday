using System.Diagnostics;

namespace DayByDay.Common.Infrastructure.Telemetry;

public static class FeatureTelemetry
{
    public const string SourceName = "DayByDay.Business";
    private static readonly ActivitySource Source = new(SourceName);

    // Operation names are constants. Never include request bodies, IDs or credentials.
    public static Activity? Start(string operation) => Source.StartActivity(operation, ActivityKind.Internal);
}
