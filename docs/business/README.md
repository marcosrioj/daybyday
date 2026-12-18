# Daily planning

Start in [Today](../frontend/README.md) and press Enter to add a task for the displayed day. In **Inbox**, the same action creates an undated task. Open a title to edit the list, content, priority and tags. A date without a time remains a `DateOnly` value. **Archive** removes an item from active views and preserves its version history.

Completing a recurring task with a due date for the first time creates the next task with a new ID. Reopening and completing the previous task again leaves the next occurrence unchanged. Monthly recurrence uses the last valid day when the target month is shorter. Timed tasks advance by whole UTC days, so their local time can shift across daylight saving changes. The calendar view projects recurring calendar events from the original series. Editing an occurrence changes the series.

## Try the three routines

The first unlock initializes three paused routines in an empty installation. They run locally without sending data to providers. Each run has its own ID.

1. Under **Routines**, select **Simulate** on **Plan my day**. In **Runs**, check the run ID and the summary beginning with **Simulation**. Simulations use sample tasks, leave your calendar unchanged and stay in the run history.
2. Create an untimed task due yesterday. Select **Review overdue tasks → Run now** and confirm. In **Runs → Awaiting approval**, review the proposed dates. **Approve** moves up to 20 overdue, untimed tasks to the run date. The proposal expires after one hour. The routine and task versions must still match. If any version differs, the entire update rolls back. Reject the stale proposal, review the current data and run the routine again.
3. Select **Weekly review → Run now** and confirm. In **Notes**, open the new summary. It counts completed and pending tasks by due date over the seven days ending on the run date and includes recent run failures. The completion date does not determine which tasks appear in the totals.

Calculations use the 200 most recent items. **Plan my day** counts overlapping events in the stored records. It does not expand the additional occurrences projected by the calendar view. Review the [known limits](../future/README.md) before enabling routines.

## Schedule a routine

Choose **Edit**, confirm the time zone and select **Preview next five times**. For weekdays at 8 a.m. in Vancouver, select `America/Vancouver` and enter `0 8 * * 1-5` under **Advanced cron**. The fields specify minute, hour, day of month, month and day of week. Cronos requires both day fields to match. A fixed time skipped by the spring clock change moves to the first valid minute. A fixed time repeated in autumn runs once. Interval schedules follow Cronos interval rules. Saving a new time zone recalculates future runs and invalidates earlier proposals.

Select **Enable** to start the schedule. Shutdown and sleep interrupt processing. On return, the scheduler records the first missed occurrence, marks a delay greater than one minute and finds the next future time. It combines any additional missed occurrences into that single catch-up run.

While the vault is locked, due runs wait for unlock. Processing resumes one run at a time. **Cancel** is available for queued runs and runs waiting for unlock. Locking leaves previously committed changes intact.
