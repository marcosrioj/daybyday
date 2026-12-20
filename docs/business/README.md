# Daily planning

Open [DayByDay on this computer](https://localhost:7443/) to go straight to **Today**. You can save [questions and answers](questions.md) and review the activity log immediately. To work with real tasks and appointments, [connect Google Tasks and Google Calendar](../integrations/google-calendar.md) in **Settings → Google**. Changes go directly to Google. If the account is disconnected, DayByDay cannot save or queue changes.

In [Today](../frontend/README.md), enter a title and press Enter to schedule a task for the displayed day. Quick capture in **Inbox** or **Tasks** creates an undated task. Choose a list when creating a task. Choose the pencil on a task to edit its title, description, scheduled date or deadline on a separate page. The [dashboard](../frontend/README.md#today-and-upcoming-events) uses the earlier of the two dates. A deadline alone counts. Assigned tasks are read-only. **Delete** removes the task from Google Tasks after confirmation.

Select **Check schedules** to inspect dates and available rules with [optional read access](../integrations/google-calendar.md#check-task-schedules). Use the check mark or curved arrow to [complete or reopen a task](../integrations/google-calendar.md#complete-one-task) for its own date. For an open repeat, [**Mark this day’s task as done**](../integrations/google-calendar.md#verify-the-next-task-before-completing-this-day) also checks that Google shows the next occurrence as open before completing the selected date. Open Google Tasks to manage repetition. Choose **Block time** on a saved task to draft a separate event using the task title. Review the time and select **Save to Google Calendar**. Changing one record later leaves the other unchanged. The calendar shows your primary Google Calendar. Completing, reopening, editing or deleting a recurring event targets the selected occurrence. A completed event remains in the day and list views. Use Google Calendar to change the entire series. Use [selection and review](../frontend/README.md#review-several-records) to update tasks or copy a calendar agenda.

## Turn email into tasks and events

With [Gmail and ChatGPT connected](../integrations/gmail.md), DayByDay reviews each new inbox message. A confirmed appointment becomes an event in your primary calendar. A concrete request with a deadline, such as a bill to pay, becomes a task in the list you chose in **Settings → Mail**. Newsletters, receipts and anything uncertain are left alone. Each created record links back to the message and shows the source **Gmail** in its history. Edit or delete it like any other record.

An assistant with `mail:read` can find and read email for you. With `mail:send` it can send, reply or forward, with files attached. With `mail:write` and Gmail management allowed it can keep drafts, label, star, archive, mark read or move mail to Trash. Link an action to the task or event it concerns. The record's history then shows the action, such as **Reply to email**, with the recipients, subject, your text and the name and size of each file, or the changes made to the email.

## Check a change

Select a task or event to open [its details](../frontend/README.md#task-and-event-details). You can [edit, defer or delete](../frontend/README.md#edit-defer-or-delete) from either view. Open an entry in **Activity** to check its source, review the change or add a note. To start from the log, open the interaction and choose **View task** or **View event**. The breadcrumb returns to the previous interaction, list or calendar period.

## Browse long lists

When a list has more than five records, use **Rows per page** to adjust its size. The browser remembers this choice for each list. Check the displayed range or select a page number. With a known total, you can also go to the last page. For more than five known pages, enter a page number and choose **Go**.

For example, choose 10 rows in **Tasks** and move to page 2 to see matches 11–20. Changing page, size or filters clears the task selection. [Review changes](../frontend/README.md#review-several-records) before moving on. A larger page still limits a single review to 25 tasks or questions.

## Save decision guidance

Under **Questions** record one preference per entry, such as a scheduling constraint. Add tags to connect related answers. You can filter open questions separately. Open [Tags](../frontend/README.md#question-and-tag-details) to see which questions share a tag, review activity or change the name across all of them. With `knowledge:read`, assistants can check relevant answers before planning. Use [the decision workflow](../integrations/mcp.md#use-answers-to-make-decisions) to distinguish saved preferences from current authorization.

## Review changes from an assistant

Use [Settings → MCP access](../frontend/README.md#mcp-access) to grant an assistant the permissions it needs. Write permissions allow a client to change or delete records. Start with read access when you only need a summary.

To see just the edits and deletions made through DayByDay, open [Activity → Filters → Changes only](../frontend/README.md#review-edits-and-deletions). Open a result to compare changed lines.

Open [Activity](../frontend/README.md#activity) and choose **Filters → Source → MCP**. Filter by action or status and open an interaction to see its result. If a request has started without a final outcome, check Google before retrying. **Add details** records context for future review without changing the task, event or original entry. Only include details you are willing to share with authorized clients.
