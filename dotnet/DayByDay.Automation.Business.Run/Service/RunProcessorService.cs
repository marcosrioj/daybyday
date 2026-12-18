using DayByDay.Automation.Business.Run.Abstractions;
using DayByDay.Automation.Business.Run.Commands.ProcessDueRuns;
using DayByDay.Common.Infrastructure.Telemetry;
using MediatR;

namespace DayByDay.Automation.Business.Run.Service;

internal sealed class RunProcessorService(ISender sender) : IRunProcessorService
{
    public async Task Process(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Run.ProcessDueRuns");
        await sender.Send(new RunsProcessDueRunsCommand(), ct);
    }
}
