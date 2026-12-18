# Daily planning

Open [DayByDay on this computer](https://localhost:7443/) to go straight to **Today**. You can save [questions and answers](questions.md), review the activity log and simulate routines immediately. To work with real tasks and appointments, [connect Google Tasks and Google Calendar](../integrations/google-calendar.md) in **Settings → Google**. Changes go directly to Google. If the account is disconnected, DayByDay cannot save or queue changes.

In [Today](../frontend/README.md), enter a title and press Enter to schedule a task for the displayed day. Quick capture in **Inbox** or **Tasks** creates an undated task. Choose a list when creating a task. Open a task to edit its title, description, scheduled date or deadline. The [dashboard](../frontend/README.md#today-and-upcoming-events) and routines use the earlier of the two dates. A deadline alone counts. Assigned tasks are read-only. **Delete** removes the task from Google Tasks after confirmation.

Select **Check schedules** to inspect dates and available rules with [optional read access](../integrations/google-calendar.md#check-task-schedules). Use the circle to [complete or reopen a task](../integrations/google-calendar.md#complete-one-task) for its own date. For an open repeat, [**Mark this day’s task as done**](../integrations/google-calendar.md#verify-the-next-task-before-completing-this-day) also checks that Google shows the next occurrence as open before completing the selected date. Open Google Tasks to manage repetition. Choose **Block time** on a saved task to draft a separate event using the task title. Review the time and select **Save to Google Calendar**. Changing one record later leaves the other unchanged. The calendar shows your primary Google Calendar. Completing, reopening, editing or deleting a recurring event targets the selected occurrence. A completed event remains in the day and list views. Use Google Calendar to change the entire series. Use [selection and review](../frontend/README.md#review-several-records) to update tasks or copy a calendar agenda.

## Try the three routines

The application creates three paused routines on startup when the routine list is empty. Under **Routines**, select **Simulate** and confirm to try one with sample tasks, even without a Google connection. Find the summary beginning with **Simulation** in **Runs**. Each run has its own ID.

To use your Google Tasks, select **Run now** and confirm. The routines count tasks across the connected lists using the routine's time zone. They save summaries in **Runs** and leave all tasks and events unchanged.

1. **Plan my day** counts open tasks due today and overdue tasks.
2. **Review overdue tasks** counts open tasks due before today. To change a due date, edit the task yourself.
3. **Weekly review** counts completed and pending tasks due in the seven days ending on the run date. It also reports recent run failures. The earlier of the scheduled date and deadline determines whether a task appears in the totals, regardless of when you completed it.

Undated tasks do not enter these counts. If the connection is missing or a read exceeds the [Google integration limits](../integrations/google-calendar.md), real runs cannot produce a summary. Check the result in **Runs** before relying on a schedule.

## Schedule a routine

Choose **Edit**, confirm the time zone and select **Preview next five times**. For weekdays at 8 a.m. in Vancouver, select `America/Vancouver` and enter `0 8 * * 1-5` under **Advanced cron**. The fields specify minute, hour, day of month, month and day of week. Cronos requires both day fields to match. A fixed time skipped by the spring clock change moves to the first valid minute. A fixed time repeated in autumn runs once. Interval schedules follow Cronos interval rules. Saving a new time zone recalculates future runs.

Select **Enable** to start the schedule. Shutdown and sleep interrupt processing. On return, the scheduler records the first missed occurrence, marks a delay greater than one minute and finds the next future time. It combines any additional missed occurrences into that single catch-up run.

Processing runs one job at a time. **Cancel** is available on queued runs in **Runs**.

## Save decision guidance

Under **Questions** record one preference per entry, such as a scheduling constraint. Add tags to connect related answers. You can filter open questions separately. With `knowledge:read`, assistants can check relevant answers before planning. Use [the decision workflow](../integrations/mcp.md#use-answers-to-make-decisions) to distinguish saved preferences from current authorization.

## Review changes from an assistant

Use [Settings → MCP access](../frontend/README.md#mcp-access) to grant an assistant the permissions it needs. Write permissions allow a client to change or delete records. Start with read access when you only need a summary.

To see just the edits and deletions made through DayByDay, open [Activity → Filters → Changes only](../frontend/README.md#review-edits-and-deletions). Open a result to compare changed lines.

Open [Activity](../frontend/README.md#activity) and choose **Filters → Source → MCP**. Filter by action or status and open an interaction to see its result. If a request has started without a final outcome, check Google before retrying. **Add details** records context for future review without changing the task, event or original entry. Only include details you are willing to share with authorized clients.
