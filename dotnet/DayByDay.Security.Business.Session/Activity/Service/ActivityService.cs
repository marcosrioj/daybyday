using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Security.Dtos.Activity;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Activity.Commands.AppendActivity;
using DayByDay.Security.Business.Session.Activity.Commands.FinishActivity;
using DayByDay.Security.Business.Session.Activity.Commands.StartActivity;
using DayByDay.Security.Business.Session.Activity.Queries.GetActivity;
using MediatR;
using Microsoft.AspNetCore.Http;

namespace DayByDay.Security.Business.Session.Activity.Service;

internal sealed class ActivityService(ISender sender, IHttpContextAccessor http) : IActivityService
{
    public async Task<ActivityPageDto> List(
        int offset,
        int limit,
        string? status,
        string? action,
        string? source,
        Guid? interactionId,
        CancellationToken ct,
        bool changesOnly = false,
        bool includeChanges = false,
        string? target = null,
        string? search = null
    )
    {
        using var activity = FeatureTelemetry.Start("Activity.List");
        return await sender.Send(
            new GetActivityQuery(
                offset,
                limit,
                status,
                action,
                source,
                interactionId,
                changesOnly,
                includeChanges,
                target,
                search
            ),
            ct
        );
    }

    public async Task<Guid> Append(ActivityAppendRequestDto request, Guid? mcpEntryId, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Activity.Append");
        return await sender.Send(new AppendActivityCommand(request, mcpEntryId), ct);
    }

    public async Task<Guid> Start(
        string action,
        string target,
        string detail,
        CancellationToken ct,
        string source = "mcp"
    )
    {
        using var activity = FeatureTelemetry.Start("Activity.Start");
        var id = await sender.Send(new StartActivityCommand(action, target, detail, source), ct);
        if (http.HttpContext is { } context)
        {
            context.Items[typeof(PendingChanges)] = new PendingChanges(id, action);
        }
        return id;
    }

    public async Task<bool> Finish(
        Guid id,
        string status,
        string target,
        string outcome,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("Activity.Finish");
        var items = http.HttpContext?.Items;
        if (items?[typeof(PendingChanges)] is not PendingChanges pending || pending.Id != id)
        {
            return await sender.Send(new FinishActivityCommand(id, status, target, outcome, null, []), ct);
        }
        // A change after this is not part of the call.
        items.Remove(typeof(PendingChanges));
        var (own, changes, others) = pending.Settle(status == "succeeded");
        return await sender.Send(
            new FinishActivityCommand(
                id,
                status,
                string.IsNullOrEmpty(own) ? target : own,
                outcome,
                changes,
                others
            ),
            ct
        );
    }
}
