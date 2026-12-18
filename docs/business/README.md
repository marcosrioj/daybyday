# Daily planning

[Connect Google Tasks and Google Calendar](../integrations/google-calendar.md) before adding tasks or appointments. DayByDay reads and saves changes directly in the connected account. Without a connection, it cannot save changes or queue them for later. Older local records stay in the encrypted database for recovery. They do not appear in the planner or transfer to Google.

In [Today](../frontend/README.md), enter a title and press Enter to create a task due on the displayed day. Quick capture in **Inbox** or **Tasks** creates an undated task. Choose a list when creating a task. Open a task to edit its title, description or due date. Assigned tasks are read-only. **Delete** removes the task from Google Tasks after confirmation.

Task due dates have no time of day. Choose **Block time** on a saved task to draft a separate event using the task title. Review the time and select **Save to Google Calendar**. Changing one record later leaves the other unchanged. The calendar shows your primary Google Calendar. Editing or deleting a recurring event affects the selected occurrence. Use Google Calendar to change the entire series.

## Try the three routines

The first unlock initializes three paused routines in an empty installation. Under **Routines**, select **Simulate** to try one with sample tasks, even without a Google connection. Find the summary beginning with **Simulation** in **Runs**. Each run has its own ID.

To use your Google Tasks, select **Run now** and confirm. The routines count tasks across the connected lists using the routine's time zone. They save summaries in **Runs** and leave all tasks and events unchanged.

1. **Plan my day** counts open tasks due today and overdue tasks.
2. **Review overdue tasks** counts open tasks due before today. To change a due date, edit the task yourself. Earlier local proposals can no longer be applied.
3. **Weekly review** counts completed and pending tasks due in the seven days ending on the run date. It also reports recent run failures. A task's due date determines whether it appears in the totals, regardless of when you completed it.

Undated tasks do not enter these counts. If the connection is missing or a read exceeds the [Google integration limits](../integrations/google-calendar.md), real runs cannot produce a summary. Check the result in **Runs** before relying on a schedule.

## Schedule a routine

Choose **Edit**, confirm the time zone and select **Preview next five times**. For weekdays at 8 a.m. in Vancouver, select `America/Vancouver` and enter `0 8 * * 1-5` under **Advanced cron**. The fields specify minute, hour, day of month, month and day of week. Cronos requires both day fields to match. A fixed time skipped by the spring clock change moves to the first valid minute. A fixed time repeated in autumn runs once. Interval schedules follow Cronos interval rules. Saving a new time zone recalculates future runs.

Select **Enable** to start the schedule. Shutdown and sleep interrupt processing. On return, the scheduler records the first missed occurrence, marks a delay greater than one minute and finds the next future time. It combines any additional missed occurrences into that single catch-up run.

While the vault is locked, due runs wait for unlock. Processing resumes one run at a time. **Cancel** is available for queued runs and runs waiting for unlock. Locking leaves previously committed changes intact.
