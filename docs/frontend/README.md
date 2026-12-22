# DayByDay web interface

Open [DayByDay on the host](https://localhost:7443/) or, after [enabling browser access through the tunnel](../integrations/cloudflare-tunnel.md), [the public address](https://daybyday.marcoslima.ca/). Only the Google account chosen during installation can sign in. Each address has its own browser session. The [development demo](#debug-the-frontend) uses a simulated signed-in owner and sample data.

## First use

1. Finish the [installation](../operations/README.md). If the installation has no primary Google client yet, **Connect Google** appears immediately. Anyone who can reach the app can see this form. The account is fixed by the installation.
2. Register the [Google Cloud](../integrations/google-calendar.md) Web application client. Keep the localhost redirect URI. For remote use, register the public callback on the same client as well. Select the downloaded **Web application client JSON**, then choose **Sign in with Google**. In the same browser, use the configured owner account and grant Tasks and Calendar access. Gmail access is optional. Complete this within five minutes. DayByDay saves the client and grant only after verification and opens **Today**. A failed attempt leaves setup available until one verified attempt succeeds.
3. In **Today**, type a task and press Enter. The first task creates a list named **My Tasks**. The task is scheduled for the displayed day. Quick add in **Calendar** creates a task for the chosen day, or an undated task in **No date**. Use the check mark to complete a task and the curved arrow to reopen it. **Block time** opens a separate calendar draft.
4. In **Calendar**, review the 30-day list, day or week. Create an all-day event or set both times. Changes to a recurring event affect the selected occurrence. Confirm the target before deleting anything.

## Sign in and sign out

With a saved client, including after an upgrade, choose **Sign in with Google**. Routine sign-in checks identity and email and returns you to the requested page. No JSON file is needed. If the client is damaged, follow [host recovery](../operations/recovery.md#recover-google-sign-in) before retrying.

Save any drafts, open the owner menu in the header and choose **Sign out**. Sign-out ends the session for this address in the current browser. Sessions last up to 30 days. Restarting the app on the host ends all browser sessions. Sign-out or session expiry clears the active page, private queries and unsaved changes. Other devices, Google integrations, MCP, Gmail notifications and the Google account’s own browser session are unaffected. Keep downloaded files and browser history private. If the app cannot confirm sign-out, keep the browser private, restore connectivity and try again.

Use **Settings → Google** to renew integration access or choose a different Google Cloud client. **Import from Google** on the same page previews and runs the [import](../integrations/google-calendar.md#import-from-google), shows the records before and after, and counts what was created, updated, unchanged or skipped because you changed it here. **Disconnect Google** asks for confirmation before removing the connections to Tasks, Calendar, Gmail and task schedules. It leaves the Google records, primary client and DayByDay sign-in in place. An expired or disconnected grant still permits sign-in. You can use **Questions**, **Activity**, **Settings** and other local features while disconnected. **Google sync** below it shows whether [two-way sync](../integrations/google-calendar.md#two-way-sync) is on, the counts by state, retries, shortened descriptions and the last pull, and has **Sync now**. A record changed in both places appears as a card with **Here** and **Google** versions and the buttons **Keep mine** and **Keep Google's**. A record that Google deleted or refused to create offers **Keep it and send it to Google again** and **Delete it here too**. A task list you deleted that Google still holds tasks in shows as a **Task list** card with **Delete it in Google too** and **Bring the list back here**. Nothing is overwritten or deleted until you choose.

## Today and upcoming events

[Today](https://localhost:7443/#/today) combines quick capture with a planning overview. Choose **Review overdue** or **Review today** for the next group of tasks. Choose **Add first task** on the setup card to focus quick capture. The card disappears once the connected account has a task. The overview keeps one group of numbers for each kind of entry, using the same colour, icon and word as [Calendar](#today-and-upcoming-events). **Tasks** counts open tasks **Today** (with completion progress), **Overdue** (earlier open work) and in the **Next 7 days** (starting tomorrow). A task enters these groups once, on the earlier of its scheduled date and deadline. **Events** counts what is still ahead **Today** and **This week**, up to Sunday. **Questions** counts the ones **Unanswered** (the server counts every one), the ones **Updated today** (added or edited since midnight in your selected time zone) and the ones updated in the **Last 7 days**. Choose a number to open that group: tasks in Calendar, today's events in Calendar on that day, unanswered questions in Questions with the **Unanswered** filter on, and the two updated numbers in Questions with the **Updated from** and **Updated to** dates set to the same days, so the list holds exactly the questions that were counted. A dash indicates missing information. The groups sit side by side on wide screens, wrap on tablets and stack on a phone. Without tasks or events the overview shows quick add for the first task and the **Questions** board still appears below it.

Below the totals, **Quick access** links to every module. Each tile shows its most useful number: upcoming **Calendar** events, unanswered **Questions** (the exact count) and whether Google is connected in **Settings**. **Search** opens Search DayByDay.

The **Questions** board follows **Your week**. **Updated per day** draws one bar for each of the last seven days, with today last and the count above each bar, so you can see when guidance was saved or changed. A question counts once, on the day of its latest update. Choose a bar to open Questions with **Updated from** and **Updated to** set to that day. **Needs an answer** lists up to three unanswered questions and **Updated this week** lists the three most recently changed, each marked **Answered** or **Unanswered**. Choose a title to open the question, **All updated this week** to open the whole seven days, **All questions** to open the list or **New question** to write one. The board appears even when Google is disconnected. If questions cannot be loaded, it says so and offers **Retry**. It counts update dates in your selected time zone. The server counts each day and the whole week, so the numbers stay exact however many questions changed.

A short **Updated** mark (pencil icon) appears on a task, a question in [Questions](#questions), a task chip in **Your week** and a row on this board when it changed in the last 2 hours. A record that is new never carries it: a task DayByDay created in the last 2 hours shows **New** instead, and a question created in the last 2 hours shows no mark. Completed tasks and read-only repeats are not marked. Google Tasks reports no creation time, so a task added directly in Google Tasks within the window also shows **Updated**. Google Calendar events report no change time, so events have no mark.

**Your week** shows today and the next six days side by side, with events and open tasks together. Events show their start time and Google colour. Tasks use a green bar. Overdue tasks join today with a red bar. Each day shows up to four entries; choose **+N more** or the day heading to open that date in Calendar. Select an entry to open its details. Select the circle beside an editable task to mark it done (undo is offered). Read-only tasks and schedule previews have no circle. Use the add buttons at the bottom of a day to create a task or event on that date. On narrower screens the week scrolls sideways.

Today has no separate task queue, agenda or future task list. Use the totals and **Your week** to reach [Calendar](https://localhost:7443/#/calendar), its [overdue tasks](https://localhost:7443/#/calendar/tasks/overdue) and a chosen day.

[Calendar](https://localhost:7443/#/calendar) opens on the current week, Monday to Sunday. It has no view tabs. Use the arrows to move one week, **Today** to return and the date field to jump to a date. Each of the seven day buttons shows how many events, tasks, overdue tasks and new tasks that day holds. Select a day to list only that day. Select it again, or choose **Show the whole week**, to see every day again. Choosing a day keeps your place on the page, and its address records the choice. Search titles, descriptions and locations. Open **Filters → Event type** to narrow the view. **Event status** narrows the results to open or [completed dates](#complete-one-date). A conflict means two busy timed events overlap, even if a filter hides the other meeting. A multi-day event appears under each day it covers and counts once.

**Calendar** shows Google Calendar events and Google Tasks together, so there is no separate Tasks or Inbox page. Every entry names its kind with an icon, a word and a colour: a blue **Event**, a green **Task**, a red **Overdue · N days** and a violet **New**. A task appears on the earlier of its scheduled date and deadline. While the week includes today, the open tasks from earlier dates form a red **Overdue tasks** panel above the days, and the earlier day says that they are listed there. Choose that earlier day to see its own tasks in place. **New** marks tasks created in the last 2 hours from DayByDay, an MCP client or Gmail sorting, using the successful create entries in [Activity](#activity). **Updated** marks other tasks that Google changed in the last 2 hours. Google Tasks does not report a creation date, so a task added directly in Google Tasks carries no mark. The **Events** and **Tasks** buttons narrow the list to one kind and show how many entries each holds. **Overdue**, **New** and **No date** list those tasks across all dates. Choose the same button again or **Back to the week** to return. Quick add creates a task for the chosen day, or for today when no day is chosen. Use the **Event** and **Task** buttons or the buttons on each day to add with the full editor. **Select** shows checkboxes for events and tasks together.

Open **Filters → Task dates** for other groups of tasks that do not depend on a week: **All dates**, **Today**, **Next 7 days**, **All future**, **No date** or **Has deadline**. A task without a date appears under **No date**, which replaces the former Inbox. These lists hide events. Quick add in **No date**, **New** and **All dates** creates a task without a date. **Check schedules**, the **List** filter, **Task status** and **Sort tasks** work in every view.

- **Series** shows occurrences sharing the same Google series ID. **Simple** handles everyday changes. **Detailed** includes the time zone, place, guests, availability, visibility, colour and reminders. **Guests** takes email addresses separated by commas or lines, up to 200. DayByDay saves them with the event and does not send an invitation. A guest who stays keeps their name and answer, and a save that does not change the list leaves it alone. Set the interval, weekdays or end condition when creating a [repeating event](../integrations/google-calendar.md#plan-recurring-events). To change the whole series, open Google Calendar.
- To copy an agenda, choose **Select**, check individual events or all matches and choose **Preview agenda**. Review the time zone, dates, times and titles before selecting **Copy**. Locations, guests, descriptions and meeting links stay out of this text.
- In [Calendar](https://localhost:7443/#/calendar), open **Filters** to choose a list, status and date group. Sort by earliest date, deadline, title or last update. Quick add uses the list chosen under **Filters → List**, or the first list returned by Google Tasks. The date groups use the earlier date, while **Has deadline** includes every task with a deadline. **Detailed** lets you set a [deadline](../integrations/google-calendar.md#schedule-a-task-and-set-a-deadline), change completion, create a subtask, [repeat the task](#repeat-a-task-and-set-reminders) and add reminders. Select **Check schedules** to inspect dates and available repeat rules from Google. The regular task list uses dates without times.

### Repeat a task and set reminders

Open a task, choose **Detailed** and find **Repeat and reminders**. Choose **Daily**, **Weekly**, **Monthly** or **Yearly**, set the interval and choose when the repeat ends: never, on a date or after a number of tasks. A weekly repeat can name its weekdays. With none chosen it repeats on the weekday of the scheduled date. A repeating task needs a scheduled date, no deadline and no parent, and **Save** stays unavailable until it has them. Completing a repeating task [opens the next one](../backend/README.md#planning-writes) on its date. Choose **Does not repeat** to stop the repeat.

A rule that the form cannot show, for example the second Tuesday of every month, appears as **Keep the current custom schedule**. It stays as it is until you choose another option. MCP and REST can write those rules.

**Add reminder** picks a date and time in the display time zone, and a task can hold up to 10. The form sends the repeat rule and the reminders only when they changed, so renaming a task never rewrites them. A signed-in tab announces a reminder of an open task when it falls due, with a message in the app and, when [browser notifications](#browser-notifications) are allowed, an alert that only says “A task reminder is due.” A reminder that fell due while no tab was open is announced when you open the app, up to 12 hours later. Each browser announces a reminder once (it keeps the IDs it announced in `localStorage` under `dbd.reminders.seen`), so a second browser or device announces it again. Completing a task silences its reminders. Closing every tab stops the alerts: a reminder never reaches a phone that has the app closed.

### Manage task lists

In **Calendar**, choose **Manage lists** beside **Check schedules**. Type a name under **New list** and choose **Add list**. A name holds 1 to 200 characters and differs from every other list, ignoring case. Up to 100 lists exist. Change a name in its row and choose **Rename**. The tasks stay in the list.

Choose **Delete** on a row. An empty list goes after **Delete list**. A list with tasks asks first: **Move them to another list** keeps every task and subtask in order in the list you pick, and **Delete the tasks with the list** removes them, with their [history](#task-and-event-details) kept. The last list can only be deleted with its tasks. A list that holds a read-only task cannot be deleted. The first task of a new installation creates **My Tasks** again when no list exists. [MCP clients](../integrations/mcp.md) have `task_list_create`, `task_list_rename` and `task_list_delete`. Calendars cannot be managed: every event lives in one primary calendar.

## Task and event details

Select a saved task or event in Today, Calendar or the [search results](#navigation-and-themes) to open its details and activity. Choose the eye icon for the same destination. Checkboxes select rows independently. Hover over an [action icon](task-actions.png), focus it with Tab or press and hold on a touch screen to read its explanation. Escape dismisses the tip.

- **Task details** shows the list, scheduled date, deadline, repeat rule, reminders, priority and any description, checklist, attachments, resources or related tasks. A badge shows the sync state: **Saved on this device**, **Synced with Google**, **Waiting to send to Google**, **Update waiting from Google** or **Sync conflict**. Check an item in the **Checklist** to save it at once, or type a new item and choose **Add item**. Under **Attachments**, choose a file of up to 10 MB, download one or remove it. **History** lists the latest changes and **Undo last change** reverses the most recent one as a whole. It fails when the record changed afterwards. Follow a parent or subtask to see its own history. A verified repeating task can also show the [day completion action](#complete-one-date). Schedule previews without a saved task still open in Google Tasks.
- **Event details** shows the selected date or time range, location, guests, availability, visibility, reminders, attachments, history and a **Join the meeting** link when one is set. Times use the time zone set in **Preferences**. An all-day event shows the last included date. Use **View day** or **View series** to browse related dates. An occurrence keeps its own history.
- [Read a formatted description](#read-formatted-descriptions-and-answers), follow a web or email link, or copy the original text.
- **Activity** lists interactions for the [exact record](../backend/README.md#read-a-record-and-its-history), newest first. On smaller screens, select **Activity** to jump there. Open an entry to compare changed fields or add a note. Closing it returns to the same record. The history starts at five entries per page.

In the main **Activity** list, open a task or event action with a matching record ID and select **View task** or **View event**. A linked mail action appears in the record's history but has no return link from the main log. Older entries without a usable identifier also have no link. Entries using Google's default-list alias keep their own history. A deleted item or disconnected Google account still allows you to read local history. Use **Retry** after a failed lookup or reconnect under **Settings → Google**. Read-only records have no edit or completion buttons.

For example, open the second page of a filtered **Calendar → Tasks → Next 7 days** list and select a task. The breadcrumb shows **Calendar → Tasks · Next 7 days → Task details**. Choose **Tasks · Next 7 days** or use Back to resume that list. A phone shows the nearest return link. The browser keeps filters and the page in memory while viewing the item. Reloading restores only the context present in the link.

### Read formatted descriptions and answers

Open a task, an event or a full answer in **Questions**. The browser automatically lays out structured text. For a formatted entry, choose **Show original** to see the exact text, then **Show formatted** to return. **Copy original** copies the saved string from either view. If clipboard access is blocked, select and copy the original manually. A simple note keeps its usual text and links.

For example, try this text in the [local demo](#debug-the-frontend).

```text
## Before the workshop

Room: Cedar
Start: 2026-12-21
Contact: studio@example.invalid

- [x] Reserve the room
- [ ] Bring **drawing paper**

| Material | Quantity | Packed |
| --- | ---: | :---: |
| Paper | 12 | [x] |
| Pencils | 3 | [ ] |

Order {"reference":9007199254740993,"items":["paper","charcoal"],"total":42.50}
```

- Use Markdown headings, blank lines between paragraphs, numbered or bulleted lists, checklists, quotes, emphasis, strikethrough, dividers, inline code and fenced code blocks. A single line break stays visible. Pasted lines starting with `•`, `[ ]` or `[x]` followed by a space and text also form lists. The progress bar counts checks across the text. [Check or move an item](#edit-formatted-text) in an editable record.
- Expand or collapse **JSON** to read objects and arrays, including values embedded in prose. The browser indents the data and highlights keys. It preserves number spelling, field order and repeated keys. Use a `json` fence to make the boundaries explicit. Invalid fenced JSON stays code.
- Separate a group of two or more `Name: Value` or `key=value` lines from other paragraphs with blank lines. Use a Markdown pipe table for comparisons. A `csv` or `tsv` fence accepts a header and one or more rows of the same width. Pasted data without a fence needs named columns, at least two data rows and a consistent pattern. Wide tables scroll within the description.
- Web addresses, including `www.`, open in a new tab. Email addresses open your mail app. Markdown links accept HTTP, HTTPS and simple email addresses. Other schemes and web addresses with credentials stay plain text. HTML and image syntax stay inert. Code and JSON do not activate links.

The [reader](../../apps/web/src/shared/ui/formatted-text.tsx) formats the source in the browser. Expand or collapse a heading, filter rows or change the view without saving. Edits update the source text that editors, list previews, search, history and [MCP clients](../integrations/mcp.md#write-for-the-browser) use. Other apps may show Markdown literally. Detection can be ambiguous, especially for numeric references and prose with commas. The reader limits tables to 20 columns and 1,000 cells. For input over 16,384 characters or a parsing failure, it displays the text with automatic links.

### Edit formatted text

Open the details of an editable task, event or question. Changes to a description go to Google Tasks or the selected Google Calendar occurrence. Changes to an answer stay in the local question, with its tags. Events with guests ask for confirmation because Google may notify them. Assigned tasks, schedule previews, locked events and the saved answer shown during conflict review stay read-only.

- Select a checkbox or focus it and press Space to save its new state immediately. In the example above, checking **Packed** for **Pencils** takes progress from 50% to 75%. Checking **Bring drawing paper** brings it to 100%.
- Start a table cell with `[ ]`, `[x]` or `[X]`. Use the marker alone or add a space and a label, as in `- [ ] Pack chalk`. This works in Markdown data rows and in tables inside `csv` and `tsv` fences. Headers, links and inline code stay unchanged. The progress bar counts all boxes in lists and tables, including filtered rows. Checking a box preserves the current sort and filter and updates the corresponding source row.
- Drag the grip beside a list item to move it with its children. You can also select the grip to show the move buttons or focus it and use the up and down arrow keys. Moving an item saves the new order.
- Double-click a paragraph, heading, list item or field value, or choose its pencil. On desktop, point to the text or use Tab to find the pencil. Choose **Save changes** or press Ctrl+Enter or Command+Enter. Enter also saves single-line values. Escape in the text box cancels. Use the full record editor to clear an answer or change complex formatting.
- Choose **Change date** when editing text or a cell with a valid date such as `2026-12-21` or local date and time such as `2026-12-21 14:30`. Select the date first if there are several. Dates with explicit time zone offsets remain text. This changes the written value only. Use the record editor to reschedule or change a deadline.
- Choose the pencil beside a **JSON** block. Select a property to highlight its value, or edit the object or array directly. Check the quotation marks and choose **Save changes**. The editor validates the JSON before saving. Other numbers and repeated keys keep their original spelling.
- Choose a column heading to cycle through ascending, descending and original order. **Filter rows** narrows the visible rows. Clear the filter and choose **Save order** to write the visible order. Sorting and filtering alone leave the original untouched. Edits in a filtered or sorted table target the corresponding source row.
- Double-click a cell or choose **Edit table** and its pencil. Press Enter, choose **Save cell** or leave the cell editor to save. Escape cancels. Use **Add row → Save row** to append a row. Under **Edit table**, choose the row's trash icon and **Confirm removal**. A CSV or TSV fence needs at least one data row. Unfenced data needs at least two. The reader rejects edits that would break the table.

**Undo text change** reverses the latest confirmed inline edit while the same revision remains open. It saves another edit and leaves the completion status alone. Reloading or receiving a newer revision clears the option. If a save fails or the record changes, review the latest version and copy any remaining draft before cancelling. Check an uncertain Google edit at Google before trying again. [Activity](#review-edits-and-deletions) shows recorded changes. Where the reader cannot match the source reliably, use the full editor.

### Complete from a checklist

Checking the last open item in a task or event offers to complete the record or **Keep open**. To complete automatically, turn on **Auto-complete tasks and events** beside the progress bar. This preference starts off and applies to both types of record in this browser. Questions have no completion action. Opening a completed checklist, editing the text or receiving a change from another client never triggers completion. A **Prepare** checklist that [Gmail sorting](../integrations/gmail.md#how-daybyday-sorts-a-message) adds to a task or event is an ordinary checklist, so checking its last box offers completion too. Choose **Keep open** for an event that has not happened yet, and leave **Auto-complete tasks and events** off when preparing alone should never finish a record.

The app saves the text first, refreshes the record and uses the new revision for [ordinary completion](#complete-one-date). It targets the displayed task or event occurrence. For a repeating task this action does not verify the next date. If the refresh or status update fails, the checklist may already be saved. Review the record before using the separate completion control. Unchecking a box keeps a completed record completed. Use the record's **Reopen** action to change that status.

### Edit, defer or delete

The list and the details page offer the same actions for an editable record. On a [narrow screen](task-actions-mobile.png) the controls sit below the title.

- The pencil opens a [separate edit page](task-edit-tablet.png). Choose **Simple** or **Detailed**. Save or cancel to return to the previous view. Following a breadcrumb, menu item or search result with unsaved changes prompts you to confirm before leaving. Creating a new item still opens a dialog.
- **Defer one day** shows the destination date in its tooltip. An open task scheduled for today or earlier moves to tomorrow. A future task moves one day from its scheduled date. An undated task can move to tomorrow unless it has a future deadline. Deadlines stay unchanged.
- An event moves one calendar day in its own time zone. A repeating event keeps its other dates. If daylight saving time makes the new time ambiguous or invalid, open the editor to choose the time.
- The trash icon opens a [confirmation](event-delete-mobile.png) with the item and date when available. Check for subtasks or guests. Only **Confirm deletion** removes the item. **Cancel** keeps the record and any edits in progress.

## Complete one date

Open the event in **Calendar** or **Today**. Check the displayed date. Choose **Mark this occurrence done** for a repeating event or **Mark event done** for a single event. Save or discard edits first. Completed events have a **Completed** label. They stay on the calendar. Reopen the event from its date to undo the [private marker](../integrations/google-calendar.md#complete-one-event).

To review completed repeats, open **Calendar → Filters**. Choose **Recurring** under **Event type** and **Completed events** under **Event status**. After reopening a date, it leaves these filtered results.

For tasks, choose the check mark beside the correct date. The [completion action](../integrations/google-calendar.md#complete-one-task) changes that record only. If the task moved, refresh before trying again. For a linked task with an available repeat rule, the editor shows the schedule.

In **Calendar**, look for the calendar with a check mark on an open, editable repeating task. This action requires a title, a scheduled date, a unique match to the schedule and a later date from the repeat rule. It excludes subtasks and tasks with a deadline. Use the ordinary check mark to complete an editable task without verifying the next date. The same icon appears on its details page and below **Title** in the [task editor](task-day-action.png), even in **Simple** mode. When Google supplies a matching schedule and a usable next date, review both dates and choose [**Mark this day’s task as done**](../integrations/google-calendar.md#verify-the-next-task-before-completing-this-day). An overdue task keeps its original scheduled date. Save or discard edits first.

The same action is available in **Check schedules**. For an overdue task, set **Starting date** to its scheduled day. DayByDay checks Google's schedule for the next open occurrence and completes only the selected date. Google manages the series. Use the circle for ordinary completion without checking the next date.

If the editor reports a problem, check the selected date under **Open Google Tasks**. Choose **Back to planner** to leave the result. Close and reopen a changed task before making another edit. **Check schedules → Refresh** updates both the task list and the schedule. Look for the [review guidance](../integrations/google-calendar.md#review-a-day-completion) if separate records share a title and date.

## Find a future task

On **Today**, select [Next 7 days](https://localhost:7443/#/calendar/tasks/next) to see open tasks from tomorrow through the seventh day. For example, on 17 December, this covers 18 to 24 December inclusive. Open [Calendar → Filters → Task dates → All future](https://localhost:7443/#/calendar/tasks/future) for later dates too. Both views use the earlier of a task’s scheduled date and deadline.

With [task schedules connected](../integrations/google-calendar.md#check-task-schedules), **Today**, **Calendar** and **Search DayByDay** include open dates from Google’s schedule for 62 days starting today. Regular tasks remain visible beyond that window. The [combined list](scheduled-items.png) counts the same task link and date once. A date that only appears in the schedule has a **Read-only** label and **Open Google Tasks** link. If DayByDay cannot identify a list, that date appears under **All lists** only. If the schedule lookup fails, regular tasks stay available. Choose **Retry schedules** to check again.

To look up repeats, [connect task schedules](../integrations/google-calendar.md#check-task-schedules) in **Settings → Google**. Select **Check schedules** in **Calendar**. Choose a starting date and window, or choose **Today** for one day. The search covers all lists, including completed tasks. With more than five dates, use **Rows per page** to change how many appear at once. A schedule without a unique matching editable record is read-only. Use **Open Google Tasks** to check it at Google.

For example, open **Calendar → Filters → Task dates → All dates** and search for “club dues”. If the active view is empty, **Show completed matches across all dates** keeps your search and list selection and shows any matching history. It leaves the tasks completed. Use **Check repeats in Google Tasks** to verify the next date of a [repeating task](../integrations/google-calendar.md#find-a-missing-repeat). **Calendar** lists events beside tasks, so a search can show both.

## Page through results

Use **Rows per page** to set the size separately for each list. The [page controls](../../apps/web/src/shared/ui/pagination.tsx) show where you are and how far the list goes. **Page 3 of 8** gives the current page and the last one. A progress bar below it fills as you move through the pages, and the range (for example `51–75 of 142`) names the rows on screen. Every list reports the number of rows that match its filters, so the status always gives the exact last page and the **First page** and **Last page** buttons are always available. Activity, Questions, tags and linked questions filter and sort on the server, then return one page with its total. If rows disappear while you are on a late page, for example after a deletion, the list moves to the new last page. On a phone, the words on **Previous** and **Next** give way to arrows so the status keeps its room. Then, **Previous** and **Next** sit on either side of the page status, with **Rows per page** and **Go to page** below. From tablet width the bar sticks to the bottom of the results while you scroll a long page. The browser remembers the size, including after reload, when local storage is available. Search and selection stay out of storage. A filter change or new page size starts at page one.

- Calendar, **Search DayByDay** and Questions start at 25 rows. Linked questions on a tag start at 5. The tags panel in Questions and backups start at 10. **Check schedules** starts at 5.
- Choose 5, 10, 25, 50 or 100 rows. **Check schedules** also offers 20. Activity and interaction history start at 25 and allow up to 50.
- Lists with a known total include a last-page button. When there are more than five pages, enter a number in **Go to page** and press Enter. For server results with no total, use the first, previous and next controls or choose a known page.

## Large collections

The web app loads every task in one request and filters, sorts and pages them in the browser, while the REST `search` routes and the MCP list tools filter and page in PostgreSQL. A measurement chose this. With synthetic data the server answered the full list of 20,000 tasks in 102 ms (10.5 MiB of JSON) and 50,000 in 252 ms (26 MiB), and Chromium on the development machine showed the first page of 20,000 tasks after 0.4 s, narrowed it by a search in 40 ms and jumped to the last page in 80 ms (50,000 tasks: 0.6 s, 60 ms, 120 ms). [scale.spec.ts](../../apps/web/tests/scale.spec.ts) repeats it with `DAY_MEASURE_SCALE=1`. The list read stops with `invalid_page` above 50,000 tasks. **Decided:** the web app keeps loading everything and moves to the server `search` routes only if a real phone or a slow link is not fast enough (that needs exact totals, an action date filter, periods, sorting and a counts endpoint for Today and the week board, and it touches `calendar-view.tsx`, the dashboard, `week-board.tsx` and about twenty Playwright scenarios that mock the whole list). That check on a device is still open in the [remaining work](../future/README.md).

## Review several records

Use the checkboxes beside records. The selection bar shows how many eligible rows you chose. In Questions, new filters and page changes clear the selection. In Calendar, a selection covers all matches across pages in the same view, up to 25 tasks, and a new filter, view or period clears it. A refreshed revision drops out. Expand **Review changes** before confirming. Closing a review without submitting makes no changes.

| Page           | Selection and action                                                                                                                                                                                                                                                  |
| -------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Calendar tasks | Up to 25 matching editable tasks. Complete, reopen or reschedule them. Pick today, tomorrow, a date or remove the scheduled date. Deadlines stay in place. Completing a repeating task may create its next occurrence in Google.                                      |
| Questions      | Select up to 25 questions. Sort the whole result by recent changes, title or unanswered first. The server orders every match before it pages. Add or remove tags with suggestions. Existing tags are preserved when adding others. A question can have up to 12 tags. |
| Activity       | Search within the current page or use the server filters to change the result set. Add details to one interaction at a time.                                                                                                                                          |

Changes are sent one record at a time. Records that already match the requested change are skipped. A conflict can leave some records saved and others unconfirmed. A lost connection, service failure or rate limit stops the remaining requests. Review the named records after refreshing before trying again. Navigating away cannot undo writes already sent.

## Local routes

The [router](../../apps/web/src/shared/lib/route.ts) uses a fragment after `https://localhost:7443/`. For example, bookmark [a week](https://localhost:7443/#/calendar/week/2026-12-18) or [overdue tasks](https://localhost:7443/#/calendar/tasks/overdue). Back, Forward and reload use the current route. Both addresses support the same fragments. The initial page request omits the fragment. A routine login sends the requested internal route to DayByDay in the sign-in request body so the server can return you there. Treat links containing record IDs as private. Search text, drafts, permissions and credentials stay out of the address bar.

The examples below use placeholders for IDs. Copy the URL while the screen is open. A date uses `YYYY-MM-DD`. A view, date, task period or series can precede details or an editor to retain context.

| Screen         | Example fragments                                                                                                                                                                                                                                                           |
| -------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Dashboard      | `#/today`, `#/today/overlay/alerts`, `#/today/task/new`, `#/today/event/new`                                                                                                                                                                                                |
| Calendar tasks | `#/calendar/tasks`, `#/calendar/tasks/overdue`, `#/calendar/tasks/new`, `#/calendar/tasks/next`, `#/calendar/tasks/future`, `#/calendar/tasks/undated`, `#/calendar/tasks/overlay/schedules`, `#/calendar/task/new/{listId}`, `#/calendar/task/view/{listId}/{taskId}/edit` |
| Calendar       | `#/calendar/week/2026-12-18`, `#/calendar/day/2026-12-18` (the week of that date with the day chosen), `#/calendar/list/2026-12-18/series/{seriesId}`, `#/calendar/new/2026-12-18`, `#/calendar/day/2026-12-18/view/{eventId}/edit`                                         |
| Record details | `#/today/task/view/{listId}/{taskId}`, `#/calendar/tasks/next/task/view/{listId}/{taskId}`, `#/calendar/day/2026-12-18/view/{eventId}`, `#/activity/view/{interactionId}/event/view/{eventId}`                                                                              |
| Questions      | `#/questions/new`, `#/questions/view/{id}`, `#/questions/view/{id}/edit`, `#/questions/view/{id}/tag/view/{tagId}`, `#/questions/tag/view/{tagId}`, `#/questions/tag/view/{tagId}/edit`, `#/questions/tag/view/{tagId}/question/view/{questionId}`                          |
| Activity       | `#/activity/view/{interactionId}`, `#/activity/append/{interactionId}`, `#/activity/view/{interactionId}/question/view/{id}`, `#/activity/view/{interactionId}/tag/view/{id}`                                                                                               |
| Settings       | `#/settings/google`, `#/settings/mail`, `#/settings/mail/stop`, `#/settings/openai`, `#/settings/openai/disconnect`, `#/settings/openai/remove-key`, `#/settings/mcp`, `#/settings/backups`, `#/settings/preferences`, `#/settings/backups/restore/{id}`                    |
| Admin          | `#/admin/overview`, `#/admin/variables`, `#/admin/people`, `#/admin/storage` (owner only; an old `#/settings/users` opens `#/admin/people`)                                                                                                                                 |

OpenAI review links need the corresponding panel and a connected account or saved key. On reload **Settings → OpenAI** shows the connection in use. If the review is for the other connection, select its panel to see the confirmation. Selecting a panel does not switch the connection in use.

From a record page, append `/edit` for its editor or `/view/{interactionId}` for a linked interaction. The editor appends `/delete` when asking for deletion confirmation. The list and details page keep the confirmation local to the current view. Reviews such as `#/calendar/tasks/bulk/tasks/reschedule` and `#/questions/bulk/tags` keep the selection in memory. Reloading discards it. Opening a link never confirms an action, restores a draft or replays a write. Choose a record again if it moved or is unavailable. Older `#/questions/edit/{id}` and `#/questions/delete/{id}` links still open the editor or a fresh confirmation.

## Questions

Open **Questions** to save guidance for recurring decisions. Questions live in DayByDay and work with Google disconnected. For example, ask “How much time should I leave between meetings?”, answer “Allow a 15-minute break for follow-up tasks” and add the tags `meetings` and `work`.

1. Select **New question**. Enter up to 500 characters and an optional answer of up to 8,000 characters. Leave the answer blank to keep the question open.
2. Focus **Tags** in the form to see existing tags and their question counts. Type part of a name to narrow the list. Click or tap a suggestion, or use the arrow keys and Enter. Escape closes the suggestions and keeps the draft open. The same controls work when editing an answer.
3. To add a new tag, type its name and press Enter or comma without highlighting a suggestion. You can paste a list such as `meetings, #wor` and choose `work` to complete the last name. **Save question** includes any pending tags. Each question accepts up to 12 unique tags of up to 48 characters each. Use letters, digits, spaces, dots, underscores or hyphens. DayByDay displays tags in lower case.
4. Choose a tag on a row or in the tags panel beside the list. Use **Find a tag** in the panel to narrow it. On screens narrower than 960 px, open **Browse tags** first. The panel closes after you choose a tag, and the chosen tag stays on the **#tag** chip above the list. Try `meetings #wor` in **Search questions and answers** and choose `work`. This finds questions tagged `work` with “meetings” in the question or answer. The **Unanswered** button shows how many questions on the page still need an answer and narrows the results to them. **Clear filters** restores the full list. A new question inherits the selected tag.
5. Open a row to read the [formatted answer](#read-formatted-descriptions-and-answers) and see when and where the last change was made. The list preview stays plain text. **Web**, **API** and **MCP** identify the channel. Choose **Add answer** or **Edit question**. If another client changed the entry, compare the saved version with your draft. Merge any changes you want to keep, choose **Keep my draft for this version**, then **Save changes**. Cancel to keep the saved version. **Delete question** requires confirmation and removes the answer too.

The [Questions page](../../apps/web/src/domains/questions/questions.tsx) is the only place for questions and tags. It defaults to 25 entries per page, most recently edited first. It checks for changes every 15 seconds while open. **Filters → Updated from** and **Updated to** keep the questions created or edited on those days in your selected time zone, both days included. Set one date for a single day. A chip beside **Unanswered** shows the range, for example **Updated Dec 11 – Dec 17**, and removes it. Moving the start past the end moves the end with it. The **Unanswered** button shows how many questions that match the other filters still need an answer, whichever page you are on. **Sort by** offers **Recently updated**, **A–Z** and **Unanswered first**, and the count beside the list shows how many questions match. The server applies both before it pages. The Today numbers and bars open Questions with these dates set. **Refresh questions** updates both results and tag counts.

Each [question row](../../apps/web/src/domains/questions/question-rows.tsx) keeps its title, answer preview, state, tags, last update and actions together. **Answered** (green check) and **Unanswered** (amber question mark) carry an icon and a word, and an unanswered row also has an amber edge and tint. A row arranges itself by its own width, so a phone stacks the same content in about three lines, a tablet or desktop shows two and no field is dropped.

The [tags panel](../../apps/web/src/domains/questions/tag-panel.tsx) holds every tag feature. It sits beside the list on wide screens and stays in view while you scroll. Each tag shows its question count. Choose the name to filter the questions. The eye, pencil and trash icons open its details, rename it or delete it after review. **A–Z** and **Most used** sort every tag on the server, then page through them. **Find a tag** and the tag page controls work independently of the question list. Tags have no page of their own, so older `#/tags` addresses open Today. Search terms and tag filters go to the local API. Save only information you want to share with authorized clients.

To let an [MCP client](../integrations/mcp.md) consult the answers, grant `knowledge:read` in **Settings → MCP access**. Both question permissions start unselected. Grant `knowledge:write` separately only if the client needs to change or delete entries. Apply changes by generating or rotating the key. A client should find relevant tags, check the latest answer and ask you about gaps or conflicts. Saved text provides context for decisions and never grants permission to act. Check **Activity** to review question tool calls.

### Question and tag details

Open [Questions](https://localhost:7443/#/questions) from the menu. Select a question title or the eye icon, or a tag's eye icon in the tags panel, to open [details](../../apps/web/src/domains/questions/knowledge-details.tsx). Use the pencil on a row or in details to edit on a separate page. **Save changes** and **Cancel** return to the view you came from. In an editor, status messages appear at the top to leave the action buttons accessible. Use the breadcrumb or Back to resume the filtered list. When leaving through a menu or breadcrumb, confirm whether to discard unsaved edits.

- **Question details** shows the full answer, tags, dates, source and revision. The pencil offers **Add answer** on an unanswered question. Select a tag here to open its details. Selecting a tag in the question list still filters that list.
- **Tag details** shows the question count and links to the questions that use the tag. For example, follow **Questions → Tag details → Question details** and choose **Tag details** to return. The details open at `#/questions/tag/view/{tagId}`, and the breadcrumb returns to the list with the tag search and sort kept.
- **Edit tag** renames the [shared tag](../business/questions.md#share-a-tag-across-questions) on every linked question. Review the count first. A duplicate name leaves both tags unchanged. If another client changes a linked question, cancel and review the tag again.
- The trash icon opens a review. **Confirm deletion** on a tag removes it from all linked questions and keeps the questions and answers. To remove it from just one question, edit that question instead.
- **Activity** shows the history for this ID. A shared rename or deletion also appears on each affected question. Changes made through a single question appear in that question’s history. Open an entry to compare changes or add details. On a phone, use **Activity** to jump to the history. From the main log, **View question** or **View tag** opens the record. If the record is gone, its local history remains available.

## MCP access

1. Open **Settings → MCP access** to check the key status and copy the local endpoint or the configured remote endpoint. The remote address is the HTTPS hostname and your user ID, which belongs to you alone. The hostname without the ID still reaches the owner's account, so a connector set up earlier keeps working. Keep `/api/mcp` on the local URL. A member opens the same page and sees only **Your MCP address** and **Connected assistants**: the key, its permissions and the local address are the owner's. Check the [public route](../integrations/cloudflare-tunnel.md#deliver-the-root-to-mcp) with `./daybyday tunnel check` before connecting.
2. Select just the permissions your client needs. New keys start with reading tasks, events and activity selected. Mail has three separate permissions: reading, sending and managing. See [Gmail permissions](../integrations/gmail.md#mcp-permissions). Choose **Generate key**, check the permissions and confirm.
3. Select **Copy key** and save it in the MCP client's private credential settings. If clipboard access fails, select the key manually. Closing this dialog hides the key permanently in the browser. Use **Rotate key** if you lose it.
4. Review the active key ID and permissions before making changes. **Rotate key** replaces the current key with the selected permissions. **Revoke key** removes access. Both require confirmation and affect every client using the key, including [local activity scripts](../integrations/mcp.md).
5. **Connected assistants** lists each assistant that signed in with [OAuth](../integrations/oauth.md), with its permissions, when it was approved and when it last renewed. **Disconnect** asks for confirmation and ends the connection at once. **Recent activity** shows the last 100 events. When an assistant sends you to approve it, the same page opens at `#/settings/mcp/connect/<request>`: it names the assistant and the host the browser returns to, ticks the permissions it asked for and lets you change them before **Allow** or **Decline**. A request that expired or was already answered says so and offers **Close**. A request an assistant made at another user's address says it is for another address and offers no **Allow**. With the `DAY_MCP_STATIC_KEY` variable off the key controls are hidden and the badge reads **Static key off**.

## Mail and OpenAI

The web app has no email composer and no mailbox view. Mail is for [MCP](../integrations/mcp.md) and a [local script](../integrations/gmail.md#send-from-a-local-script), and Gmail keeps its own connection under **Settings → Google** and **Settings → Mail**.

**Settings → Mail** shows whether Gmail is allowed, whether Gmail management for drafts, labels, stars, archive and Trash is allowed, and the push endpoint to use in Google Cloud. Enter the Pub/Sub names, choose whether to create tasks and events from relevant email, pick the task list and time zone, then choose **Save mail settings**. Choose **Start notifications** to begin or restart an expired Gmail watch. For an active watch, use **Renew notifications** to extend it or **Stop notifications** to stop it after confirmation. The panel shows the last review and its counts: messages reviewed, skipped by filters, ignored by OpenAI, records created and failures. A hint names what the filters skip, including mail from your own address. A failed review shows a card with the problem, its effect and the error code. When a relevant action is available, the card includes a link or button. **Recent failures** links each failed message to Gmail. The [problem map](../../apps/web/src/domains/settings/mail-problems.ts) turns stable codes into this text. Provider messages never reach the page. See [Gmail](../integrations/gmail.md).

**Settings → OpenAI** chooses how DayByDay reaches OpenAI. The **Connection** switch opens the **ChatGPT plan** or **OpenAI Platform** panel and marks the one in use. To sign in with ChatGPT, use [localhost](https://localhost:7443/#/settings/openai) on the host computer. The plan panel signs in through the [loopback callback](../integrations/chatgpt.md#connect-chatgpt-to-the-app) and returns to that tab. The remote page explains where to sign in. The Platform panel takes an API key in a password field, then shows only its last four characters with **Replace key** and **Remove key**. Choose a model and a reasoning level. **Save model** updates the connection in use. For the other connection, **Use ChatGPT plan** or **Use OpenAI Platform** saves the choice and switches connections. A compatible reasoning level carries over when switching models. Otherwise a plan model starts at its lowest available level and a Platform model at **Model default**.

**Disconnect ChatGPT** and **Remove key** ask for confirmation. If OpenAI does not confirm revocation, DayByDay removes the local ChatGPT tokens and displays a warning. Remove DayByDay in ChatGPT connection settings as well. The old `#/settings/chatgpt` link opens this page. See [OpenAI](../integrations/openai.md#choose-the-connection).

Tasks and events created from email show the source **Gmail** in Activity and in their history. Email sent, answered or organized by an assistant appears in the history of its linked task or event, for example as **Send email**, **Reply to email**, **Forward email**, **Create draft** or **Organize email**. Open it to read the recipients, subject and text, or the changes made to the email.

## Notifications

Choose the **Notifications** bell in the header to review the latest 100 tasks and events created by [Gmail sorting](../integrations/gmail.md#receive-new-email), newest first. The badge counts unread notifications. The bell updates every 15 seconds while the tab is active and when you return to it. Choose **Refresh notifications** to check now. A brief message announces new unread items after the initial load.

- Each entry shows the type and creation time in your selected time zone. Select a title to mark the notification as read and open the [task or event](#task-and-event-details). Later edits or deletions at Google leave the saved notification unchanged.
- Choose **Mark as read** to clear one unread indicator without opening the record. **Mark all as read** applies to the unread items in the list. New arrivals stay unread.
- Your signed-in browsers share the same read status. Reading a notification leaves the Gmail message and the Google record unchanged.

For [overdue tasks](https://localhost:7443/#/calendar/tasks/overdue), choose **Review overdue** on Today. If the list fails to load, choose **Retry**. For a missing entry, check [Gmail sorting and delivery](../integrations/gmail.md#limits-and-troubleshooting).

### Browser notifications

Sign in over HTTPS. If your browser supports notifications and you haven't made a choice, DayByDay offers to turn on alerts each time you open the app. Select **Enable alerts** or choose the bell to request permission. Choose **Allow** to receive alerts. If you dismiss the prompt, open the bell again or choose **Enable browser notifications** in the dialog or in a new arrival message.

Keep a signed-in tab open. With permission, DayByDay also checks every 15 seconds in the background. The browser may delay these checks. Each new unread item triggers a [DayByDay alert](../security/README.md#what-remains-visible) saying “Task created from Gmail.” or “Event created from Gmail.” Select the alert to bring the tab forward and open the bell. If a dialog is already open, DayByDay keeps it in place to protect your work. The item stays unread until you open its title or mark it as read. Closing all tabs stops new alerts. Reopening DayByDay loads the list without announcing earlier items. [Task reminders](#repeat-a-task-and-set-reminders) use the same permission and the same open tab, and they do not appear in the bell.

If alerts are blocked, change the notification permission in the browser's site settings and check your device's notification settings. Localhost and the public hostname have separate permissions. The bell still works when alerts are blocked or unavailable.

## Admin

[Admin](../operations/admin.md) is the owner's area for running the installation, at `#/admin` and in the sidebar under **Administration**. It has **Overview**, **Variables**, **People** and **Storage** and is built in [domains/admin](../../apps/web/src/domains/admin). A member does not see it, and opening `#/admin` as a member goes to Today because the server answers every admin route `403 owner_only`. **People** moved there from Settings. **Variables** saves a value with **Save** and returns to the starting value with **Reset**, and shows whether each value is saved, comes from the host environment or is the default. **Storage** reports the attachment and backup files and offers **Move into the store** and **Remove unused files**, which stay disabled while the store is unreachable.

## Backups

Open **Settings → Backups** in the [installed app](https://localhost:7443/). You can back up questions, answers, tags, activity, and mail and OpenAI settings even when Google is disconnected. Activity can retain changed or deleted task and event fields. Live Google records, notifications, credentials, the MCP key and browser preferences stay outside these files. Saved backups and attachments are kept in the [object store](../backend/object-storage.md) and the page answers `storage_unavailable` while it does not respond.

1. Choose **Create backup**. Check the new **Manual** entry under **Saved backups**. The list defaults to ten copies per page, most recently saved first. Each row shows the time the data was captured in your selected time zone.
2. Choose **Download** on that row. Store the `.daybyday.json` file in a private location. It contains unencrypted data and may include sensitive answers and interaction details.
3. To bring a copy back, choose **Upload backup** and select a trusted, unchanged file of up to 32 MiB. DayByDay checks the file before saving it. The **Uploaded** entry shows both the original date and the upload date. Uploading alone leaves the active database unchanged.
4. To replace local data, finish pending edits and choose **Restore** on the intended row. Check the date, record counts and **Settings**, which shows **Mail and OpenAI** or **Not included**. Only a copy with **Mail and OpenAI** replaces those settings. Choose **Cancel** to leave everything as it is. To proceed, type `RESTORE` and select **Restore database**. DayByDay saves a **Safety copy** of your previous data before replacing it.
5. Check the restored data and reload any other open tabs. A copy marked **Not included** restores records and keeps your current settings. This applies to versions 1 and 2 and can also apply to a version 3 safety copy if the previous settings could not be read. Check **Settings → Mail** and **Settings → OpenAI** after restoring a copy with settings. See [backup formats](../operations/recovery.md#choose-a-backup). To return to the previous records, restore the corresponding **Safety copy** using the same steps.

If restoring fails or the connection drops, refresh the list, check the current records and verify **Settings → Mail** and **Settings → OpenAI** before retrying. File changes can survive a failed restore. Follow the [recovery checks](../operations/recovery.md#if-a-restore-fails). Keep room for a safety copy. See [database recovery](../operations/recovery.md) for storage limits and the separate procedure for PostgreSQL `.dump` files.

## Activity

Open **Activity** to see interactions in reverse chronological order. Each row shows an icon for the action, its title, a preview of the details or outcome, the source, the local time and a status. A status always has an icon, a word and a colour: a red **Failed**, a blue **Started**, a green **Succeeded** or a grey **Cancelled**. A purple **Changes** mark shows that the row recorded an edit or deletion. Above the list, the status buttons filter the whole log. Choose one to show only that status, with the number of matching entries on its button, and choose it again to clear it. **Search activity** matches the action name, details, outcome, target and IDs on the server, ignoring case, and the count above the list shows how many entries match. **Changes only** sits beside the status buttons and works the same way. On a phone the five buttons wrap onto several lines, so none of them hides behind a sideways scroll. Open **Filters** to combine **Action** and **Source**. For example, choose **Failed**, then **Create event** and **MCP** to find unsuccessful requests. Clear the filters to return to the full log.

1. Open a row to read the result, target when available, interaction ID and related entries. **Started** alone does not confirm success. Check the corresponding Google record before retrying a task or event creation.
2. Expand **Add details**, enter up to 2,000 characters and choose **Add to log**. For example, enter “Confirmed the new workshop date with the group.” DayByDay adds a separate entry linked to the original interaction. This leaves the Google record and the original log entry unchanged.
3. Each entry shows its own **Source** in interaction details and in task, event, question and tag histories. A note added here shows **Web** even if the original action came from **MCP**, **API** or **Gmail**. Older source names remain visible. An empty source appears as **Unknown**. Select the entry to reopen the same history. Authorized [MCP clients](../integrations/mcp.md) may read details. Keep sensitive content out of the log.

Activity starts at 25 entries per page. While the page is open, the browser checks for updates every 15 seconds. Use **Refresh activity** to check immediately. The [interaction log](../../apps/web/src/domains/activity/activity.tsx) uses the server's filters and keeps text submitted through the form out of URLs. Typed search text travels in a `DayByDay-Search` header, like the record `DayByDay-Target` header, so it stays out of URLs and request logs. Rows per page offers up to 100.

### Review edits and deletions

Open **Activity** and choose **Changes only**. Combine it with a source or action to see, for example, tasks deleted by an assistant. Open a row marked **Changes**. The [comparison](../../apps/web/src/domains/activity/activity-diff.tsx) groups changes by field. Red lines with a minus sign show the old value and its line number. Green lines with a plus sign show the new value and its line number. A deletion has only removed lines. Unchanged lines are hidden. Select **Show more** on a long field to continue reading.

DayByDay records confirmed edits and deletions made through this installation, including task and event status changes, edits to questions and answers, and shared tag changes. An MCP change appears within the original interaction. Entries from before comparison tracking and changes made directly at Google have no comparison. A status update shows the status alone. The comparison cannot restore an item.

Values are visible to the signed-in owner and remain in the database and [private backups](../operations/recovery.md#choose-a-backup) after deletion. Keep credentials out of free text. Some values appear as `[redacted]` or `[value too long]`. If the app reports an unconfirmed log entry after saving, refresh the item before taking any further action.

## Navigation and themes

The [main navigation](../../apps/web/src/app/navigation.tsx) groups pages under **Modules**, **Administration** and **Account**. Open **Settings** under **Account** to manage **Google**, **Mail**, **OpenAI**, **MCP access**, **Backups** and **Preferences**. Below 1280 px the Settings sections form one row of tabs that scrolls sideways. The open section stays in view and a faded edge shows where more sections wait. At 1280 px and above, collapse the sidebar for more space or expand it to see page names. Below 1280 px, **Menu** opens the same navigation in a drawer. Escape closes it and returns focus to **Menu**.

The toolbar and panels share the available width with 12–32 px side margins. The toolbar shows the current page and a help button. [Record details](#task-and-event-details) include a return link for the originating view. Open the owner menu to toggle **Dark mode** or choose **Preferences** to search for a time zone.

In **Refine view**, search stays visible. Choose **Filters** for secondary controls. The count beside **Filters** covers the secondary choices. **Clear filters** also clears the search. Below desktop width, labelled cards replace aligned columns. Searchable lists accept part of a name. Use the arrow keys and Enter to select a match. Escape closes the choices and keeps the previous value.

- Choose **Search DayByDay** in the toolbar or press Ctrl + K or Command + K to find pages, loaded tasks, the next 30 days of events and question tags. On a phone, look for the magnifying glass. Type `#` to see only tag suggestions. Choose a tag to open [Questions](#questions) with that filter applied. Try `calls #wor` and choose `work` to keep “calls” as a text filter. Suggestions use the local tag API, and your search stays out of the browser address bar.
- Open [Notifications](#notifications) to see which tasks and events DayByDay created from incoming mail.
- In **Settings → Preferences → Appearance**, choose **System** to follow the browser colour scheme. **Light** and **Dark** override it for this browser. The [startup script](../../apps/web/public/theme.js) applies the saved choice before rendering.
- The [preferences provider](../../apps/web/src/providers/preferences.tsx) uses Canadian English and defaults to `America/Vancouver`. Web Storage holds the time zone, appearance override, sidebar preference, checklist completion preference and row counts for each list. Records and search text stay out of Web Storage.

## Implementation and maintenance

- [src/app](../../apps/web/src/app/) binds navigation to the workspace. [src/domains](../../apps/web/src/domains/) contains planning, questions, activity, mail and settings. [src/providers](../../apps/web/src/providers/) manages preferences and local requests. [src/shared](../../apps/web/src/shared/) contains layouts, controls, constants, types and date helpers.
- The [session provider](../../apps/web/src/providers/session.tsx) reads [session status](../backend/README.md#owner-sessions) and an anti-forgery token from the same host. It mounts the workspace and starts private queries only after confirming an active owner session. Sign-out and expired sessions stop pending browser requests and [clear private queries](../../apps/web/tests/session.test.tsx). Tabs on the same origin share sign-out notifications when BroadcastChannel is available. [Google settings](../../apps/web/src/domains/settings/google.tsx) sends the client ID and secret to that host only when configuring a web client. The [redirect check](../../apps/web/src/platform/google.ts) accepts only the Google consent endpoint with the current origin's callback. The server handles the OAuth exchange. The browser clears the returned status marker from the URL before rendering Settings.
- [MCP settings](../../apps/web/src/domains/settings/mcp.tsx) reads the endpoint and current permissions independently of Google. Key changes include the previous key ID for concurrency checks. A newly issued key stays in component memory until dismissal or page exit.
- The [bell](../../apps/web/src/domains/mail/notifications.tsx) reads the [owner notification API](../backend/README.md#mail-notifications) independently of the current task and event lists. New arrivals refresh the corresponding Google data.
- [Mail settings](../../apps/web/src/domains/settings/mail.tsx) keep typed values visible if a status refresh fails. Choose **Retry** to restore the Gmail watch controls and enable saving. A change to the saved configuration, including a save in another tab, reloads the form. [OpenAI settings](../../apps/web/src/domains/settings/openai.tsx) poll every two seconds only while a ChatGPT sign-in is pending. A typed API key stays in component state until it is saved or the page closes, and the server never returns it. The [sign-in check](../../apps/web/src/platform/openai.ts) accepts only the OpenAI authorization page with the fixed loopback callback.
- [Backup settings](../../apps/web/src/domains/settings/backups.tsx) lists local copies and transfers files through the same-origin HTTP client. The [restore dialog](../../apps/web/src/domains/settings/restore-backup.tsx) requires explicit confirmation, warns a member at their backup limit that the oldest other backup will be deleted, names the deleted backup in the success notice (the page reads the list again and compares it with the list from before the restore) and refreshes local records on success. The development demo displays a reminder to use the installed app.
- Follow task creation from `Capture` in [rows.tsx](../../apps/web/src/domains/planning/rows.tsx) to `saveItem` in the [HTTP client](../../apps/web/src/platform/api.ts). The browser polls for updates and refreshes after writes. There is no offline write queue.
- Write visible text, accessible names, errors and fixtures in English. Render user content as text in its original language. Map stable API errors to safe messages without echoing server diagnostics.

## Design references

The [design tokens](../../apps/web/src/css/app.css) follow the [Builder2 reference](../architecture/reference-map.md) with blue actions, a compact sidebar and side-by-side planning panels on wide screens. The app bundles [Manrope](../../apps/web/public/Manrope-OFL.txt) for body text, [Sora](../../apps/web/public/Sora-OFL.txt) for headings and [Rubik](../../apps/web/public/Rubik-OFL.txt) for the wordmark. The [interface guide](interface-guide.md) covers the retained menus, filters and review controls.

The [Google sign-in button](../../apps/web/src/assets/google-sign-in.png) comes from the [official Google Identity button assets](https://developers.google.com/identity/branding-guidelines). Vite packages the unmodified image with the frontend.

## Debug the frontend

Use Node 24.15.0 and npm 11.12.1. From the repository root, install dependencies once and again after a lockfile change. Start the local demo with the last command.

```sh
cd apps/web
npm ci --strict-peer-deps
npm run dev
```

From the root you can also start it with `npm --prefix apps/web run dev`. Open [the local demo](http://127.0.0.1:5173/) and look for the **Local UI demo** banner. Port 5173 must be free. Stop Vite with Ctrl + C.

Use only sample content. The [demo transport](../../apps/web/dev/demo.ts) starts with a sample task, [tagged questions](../../apps/web/dev/questions.ts) and a simulated [activity log](../../apps/web/dev/activity.ts). Add a task, create a calendar event, answer a question or append details to an interaction. A reload resets the sample data. The demo keeps records in memory, simulates one instance per created event and rejects unsupported operations. Connecting Google, issuing keys and live provider requests require the installed host. The [development configuration](../../apps/web/dev/vite.config.ts) runs separately from the production build.

For a breakpoint, open `apps/web` in your editor and find `const draft` in the `Capture` form's `submit` function in [rows.tsx](../../apps/web/src/domains/planning/rows.tsx). Start the browser debugger and add a task on **Today**.

- In [VS Code](https://code.visualstudio.com/docs/nodejs/browser-debugging), run **Debug: Open Link** and enter the demo URL.
- In [Rider](https://www.jetbrains.com/help/rider/Debugging_JavaScript_in_Chrome.html), create a **JavaScript Debug** configuration for the same URL in a Chromium browser.

The demo cannot trigger C# breakpoints. For C# breakpoints, use the [backend debugging guide](../execution-guide.md#debug-the-net-projects).

## Local verification

The [daybyday-web package](../../apps/web/package.json) uses Node 24.15.0 and npm 11.12.1. The lockfile pins [React and React DOM](https://react.dev/versions) 19.3.1, Vite 8.4.4, Tailwind 4.3.5 and TypeScript 5.9.3. The openapi-typescript 7.13.0 generator requires TypeScript 5.x. Strict dependency resolution rejected TypeScript 6.0.3 with this generator.

```sh
cd apps/web
npm ci --strict-peer-deps
npm run lint
npm run locales:check
npm run typecheck
npm test
npm run build
npm audit --audit-level=high
npx --no-install playwright install chromium firefox webkit
npm run e2e
```

The locale check verifies the initial HTML language, the formatter locale and the absence of the old language selection code. Review new copy manually. The browser tests start a loopback preview and intercept API requests with synthetic data. [Sign-in tests](../../apps/web/tests/sign-in.spec.ts) serve the production build from disk under both intercepted HTTPS origins and simulate Google callbacks. Use the HTTPS installation for daily work. Browser binaries require compatible system libraries. On Linux, review missing system libraries locally with `npx --no-install playwright install-deps --dry-run chromium firefox webkit` from `apps/web`.

See the [visual review](visual.md) for screenshots and browser test coverage.

## Update the API contract

Build the backend in Release using the [execution guide](../execution-guide.md), then run these commands from the repository root.

```sh
DAY_EXPORT_SCHEMA="$PWD/docs/backend/openapi.json" dotnet test tests/DayByDay.Common.Infrastructure.Test.IntegrationTest -c Release --no-build --filter FullyQualifiedName~OpenApiTests
npm --prefix apps/web run api:generate
npm --prefix apps/web run typecheck
```

Review the [OpenAPI export](../backend/openapi.json) and [generated types](../../apps/web/src/platform/openapi.ts). Update [frontend mappings](../../apps/web/src/shared/types/contracts.ts), the HTTP client and tests together.
