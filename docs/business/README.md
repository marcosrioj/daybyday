# Daily planning

[Sign in](../frontend/README.md#sign-in-and-sign-out) to open **Today** or return to a bookmarked view. After sign-in you can save [questions and answers](questions.md) and review activity even with a disconnected integration. Tasks and appointments are saved in DayByDay and work without Google. To bring in existing records, [connect Google Tasks and Google Calendar](../integrations/google-calendar.md) in **Settings → Google** and choose **Import from Google**. The import copies Google data here and never writes to Google. A task or event you changed in DayByDay is kept when you import again.

A task can carry a priority, an estimate, reminders, a checklist and attachments. An event can carry guests, a meeting link and attachments. Every change is kept in a history for 180 days, and **Undo last change** on the details page reverses the latest one.

In [Today](../frontend/README.md), enter a title and press Enter to schedule a task for the displayed day. Quick capture in **Calendar** creates a task for the chosen day, or an undated task in **No date**. Choose a list when creating a task. Choose the pencil on a task to edit its title, description, scheduled date or deadline on a separate page. The [dashboard](../frontend/README.md#today-and-upcoming-events) uses the earlier of the two dates. A deadline alone counts. Assigned tasks are read-only. **Delete** removes the task from Google Tasks after confirmation.

Select **Check schedules** to inspect dates and available rules with [optional read access](../integrations/google-calendar.md#check-task-schedules). Use the check mark or curved arrow to [complete or reopen a task](../integrations/google-calendar.md#complete-one-task) for its own date. For an eligible open repeat without a parent or separate deadline, [**Mark this day’s task as done**](../integrations/google-calendar.md#verify-the-next-task-before-completing-this-day) also checks that Google shows the next occurrence as open before completing the selected date. Open Google Tasks to manage repetition. Choose **Block time** on a saved task to draft a separate event using the task title. Review the time and select **Save to Google Calendar**. Changing one record later leaves the other unchanged. The calendar shows your primary Google Calendar. Completing, reopening, editing or deleting a recurring event targets the selected occurrence. A completed event remains in the day and list views. Use Google Calendar to change the entire series. Use [selection and review](../frontend/README.md#review-several-records) to update tasks or copy a calendar agenda.

## Turn email into tasks and events

To [sort incoming mail](../integrations/gmail.md#receive-new-email), connect Gmail, configure the tunnel and Pub/Sub, and make sure the host has a ready [OpenAI Platform key](../integrations/openai.md) (the owner sets it once for everyone). In **Settings → Mail**, enable sorting, choose a task list and time zone, save and start notifications. Connecting the accounts alone leaves sorting off.

DayByDay filters new inbox messages and asks the selected model to identify requests and appointments. It can create a task in the chosen list or an event on your primary calendar. When Google confirms creation, open [Notifications](../frontend/README.md#notifications) and choose the title. The description includes a link to the Gmail conversation and, when the email asks you to bring, read or arrange something beforehand, a short **Prepare** checklist. Review the result before acting, especially links, payment requests, unfamiliar senders and overnight events. The [sorting guide](../integrations/gmail.md#how-daybyday-sorts-a-message) explains the limits. The record's activity shows **Gmail** as its source. Edit or delete the record as usual.

An assistant with `mail:read` can find and read email for you. With `mail:send` it can send, reply or forward, with files attached. With `mail:write` and Gmail management allowed it can keep drafts, label, star, archive, mark read or move mail to Trash. You can link message, conversation and draft actions to a task or event. Managing a label itself has no planning link. The record's history then shows the action, such as **Reply to email**, with the recipients, subject, your text and the name and size of each file, or the changes made to the email.

## Check a change

Select a task or event to open [its details](../frontend/README.md#task-and-event-details). You can [edit, defer or delete](../frontend/README.md#edit-defer-or-delete) from either view. Open an entry in **Activity** to check its source, review the change or add a note. For an interaction about a task or event with a usable ID, choose **View task** or **View event**. A linked mail action appears in the record’s history. To return to that record from a mail entry, find it in Tasks or Calendar. The breadcrumb returns to the previous interaction, list or calendar period.

## Browse long lists

When a list has more than five records, use **Rows per page** to adjust its size. The browser remembers this choice for each list. Check the displayed range and the status, such as **Page 3 of 8**, or select a page number. Every list reports its total from the server, so the status always shows the exact last page and you can go to it. For more than five pages, enter a page number and choose **Go**.

For example, choose 10 rows in **Calendar** and move to page 2 to see matches 11–20. Changing the page or size keeps the selection. Changing filters, the view or the period clears it. [Review changes](../frontend/README.md#review-several-records) before moving on. A larger page still limits a single review to 25 tasks or questions.

## Save decision guidance

Under **Questions** record one preference per entry, such as a scheduling constraint. Add tags to connect related answers. You can filter open questions separately, and [Today](../frontend/README.md#today-and-upcoming-events) shows how many were added each day and which still need an answer. Use the tags panel beside the questions ([details](../frontend/README.md#question-and-tag-details)) to see which questions share a tag, review activity or change the name across all of them. With `knowledge:read`, assistants can check relevant answers before planning. Use [the decision workflow](../integrations/mcp.md#use-answers-to-make-decisions) to distinguish saved preferences from current authorization.

## Review changes from an assistant

Use [Settings → MCP access](../frontend/README.md#mcp-access) to grant an assistant the permissions it needs. Write permissions allow a client to change or delete records. Start with read access when you only need a summary.

To see just the edits and deletions made through DayByDay, open [Activity and choose Changes only](../frontend/README.md#review-edits-and-deletions). Open a result to compare changed lines.

Open [Activity](../frontend/README.md#activity) and choose **Filters → Source → MCP**. Filter by action or status and open an interaction to see its result. If a request has started without a final outcome, check Google before retrying. **Add details** records context for future review without changing the task, event or original entry. Only include details you are willing to share with authorized clients.
