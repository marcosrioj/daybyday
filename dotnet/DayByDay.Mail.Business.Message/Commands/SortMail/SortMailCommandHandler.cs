using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Projections;
using DayByDay.Mail.Business.Message.Queries.FindRepeatedEvent;
using DayByDay.Mail.Business.Message.Queries.FindRepeatedTask;
using DayByDay.Mail.Business.Message.Sync;
using DayByDay.Models.Mail.Dtos.Mail;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.SortMail;

internal sealed class SortMailCommandHandler(
    IOpenAiService openai,
    ITasksService tasks,
    ICalendarService calendar,
    OperationContext operations,
    IActivityService activity,
    MailStore store,
    ISender sender,
    TimeProvider clock
) : IRequestHandler<SortMailCommand, TriageResult>
{
    public async Task<TriageResult> Handle(SortMailCommand command, CancellationToken ct)
    {
        var (access, id, settings) = command;
        var message = await access.Provider.Get(access.Token, id, ct);
        if (!MailTriage.Reads(message, settings, access.Email))
        {
            return TriageResult.Skipped;
        }

        var zone = TimeZoneInfo.FindSystemTimeZoneById(settings.Zone);
        var now = clock.GetUtcNow();
        var today = MailTriage.Today(now, zone);
        var (provider, externalId) = MailProjection.Source(access.Provider, message);
        var source = MailTriage.SourceOf(message, provider, externalId);
        var output = await openai.Respond(MailTriage.Prompt(message, source, settings.Zone, zone, now), ct);
        var decision = MailTriage.Parse(output, today);
        if (decision.Kind == "ignore")
        {
            return TriageResult.Ignored;
        }
        return await Create(
            decision,
            source,
            settings,
            zone,
            today,
            access.Provider.WebLink(access.Email, source.ThreadId),
            ct
        )
            ? TriageResult.Created
            : TriageResult.Ignored;
    }

    // False when the planner already holds what the email is about. The activity log says so.
    private async Task<bool> Create(
        MailTriage.Decision decision,
        MailTriage.Source source,
        MailState settings,
        TimeZoneInfo zone,
        DateOnly today,
        string link,
        CancellationToken ct
    )
    {
        var kind = decision.Kind;
        var notes = MailTriage.Description(decision, source, link);
        string action;
        string target;
        string? existing;
        Func<Task<string>> create;
        Func<string?, bool> valid;
        if (kind == "task")
        {
            action = "task_create";
            target = $"list={settings.TaskListId}";
            valid = MailRules.ValidTaskId;
            existing = await sender.Send(
                new FindRepeatedTaskQuery(
                    decision.Title,
                    decision.Date,
                    today,
                    source.From,
                    source.ThreadId,
                    link
                ),
                ct
            );
            create = () =>
                tasks.Create(
                    new TaskCreateRequestDto(
                        settings.TaskListId!,
                        decision.Title,
                        notes,
                        decision.Date,
                        Completed: false,
                        Provider: source.Provider,
                        ExternalId: source.ExternalId
                    ),
                    ct
                );
        }
        else
        {
            action = "event_create";
            target = "primary";
            valid = MailRules.ValidEventId;
            var draft = MailTriage.Draft(decision, source, settings.Zone, zone, notes);
            existing = await sender.Send(new FindRepeatedEventQuery(draft, decision.Date!.Value, link), ct);
            create = () => calendar.Create(draft, ct);
        }

        var entry = await activity.Start(action, target, MailTriage.Detail(source), ct, source: "mail");
        var status = "failed";
        var outcome = "Creation failed. Check the planner before creating it manually.";
        try
        {
            var id = existing ?? await create();
            if (!valid(id))
            {
                throw new ApiErrorException("mail_triage_failed", 502);
            }
            status = "succeeded";
            target += $" {kind}={id}";
            // The same email can arrive twice, or an assistant may have saved it first.
            if (existing != null || operations.Existing)
            {
                outcome = $"Nothing was created. The planner already has this {kind}.";
                return false;
            }
            outcome = kind == "task" ? "Task created from email." : "Event created from email.";
            // A confirmed write must never be repeated because the local notification failed.
            var receipt = new MailNotificationDto(
                entry,
                kind,
                ActivityDetail.Valid(decision.Title) ? decision.Title : "[redacted]",
                id,
                kind == "task" ? settings.TaskListId : null,
                clock.GetUtcNow(),
                Read: false
            );
            try
            {
                store.UpdateNotifications(current => MailRules.Notify(current, receipt));
            }
            catch (ApiErrorException error) when (error.Message == "mail_unavailable")
            {
                outcome += " The notification could not be saved.";
            }
            return true;
        }
        finally
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await activity.Finish(entry, status, target, outcome, deadline.Token);
        }
    }
}
