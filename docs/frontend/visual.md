# Web interface visual review

The [Playwright suite](../../apps/web/tests/web.spec.ts) serves the production build on loopback and intercepts API and sign-in requests. All records and accounts are synthetic. The [verification record](../verification.md) distinguishes browser checks from host and provider tests.

| Scenario          | What the browser tests exercise                                                                                                                                                                                                                   |
| ----------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Owner entry       | Shows only setup or sign-in until the owner is authenticated. Signed-in owners can use Questions with its tags, Settings, Activity and MCP controls with the Google grant disconnected.                                                           |
| Google            | Redirect addresses to register, same-tab connection through a simulated Google page, callback status handling, a host with no client and confirmed disconnection.                                                                                 |
| MCP               | Local and remote endpoint display, default scopes, confirmation, one-time copy fallback, key rotation and revocation.                                                                                                                             |
| Backups           | Create, download, choose a file, upload, reject invalid files, paginate and review the restore confirmation. Check keyboard cancellation, the required confirmation text and the safety copy after restoration.                                   |
| Responsive layout | First use, Today, editor, calendar, Questions with its tags, Activity and settings at 360, 768 and 1440 px. The 768 px test uses dark mode. Enlarged text is checked separately at 720 × 450 px.                                                  |
| Keyboard          | Enter saves a task. Escape dismisses suggestions before closing an editor. Ctrl + K opens the search panel. Choosing a tag opens Questions and keeps the preceding words as a text filter. Mobile navigation and calendar views work by keyboard. |
| Planning          | Selecting a list, completing and undoing tasks, paginating and filtering records, creating, editing and deleting events, conflicts and disconnected provider handling.                                                                            |
| Questions         | Tag suggestions and counts in search, browsing and editing, pasted lists, keyboard selection, phone layouts, unavailable suggestions, concurrent MCP changes and opt-in permissions with Google disconnected.                                     |
| Activity          | Status buttons with counts, combined filters, changed lines, deletion on a narrow screen, keyboard return, pagination, linked details, preserving a rejected draft and displaying markup as plain text.                                           |
| Appearance        | System, Light and Dark choices under Settings → Preferences. An explicit choice survives reload. System removes the override. The [component tests](../../apps/web/tests/web.test.tsx) check 12 text and background combinations in both themes.  |

The [sign-in scenarios](../../apps/web/tests/sign-in.spec.ts) intercept requests to both HTTPS addresses and Google. They check a host with no Google client (no form, a disabled button and the variable names), a rejected owner and retry, opening a bookmarked page, access before authentication, same-origin sign-out across tabs, HTTP 401, expiry, a damaged client message and the read-only OpenAI status on the remote page. These are browser simulations.

The [question and tag scenarios](../../apps/web/tests/knowledge-records.spec.ts) follow links between records and Activity. They check returning to filtered lists, editing from a row or details, a duplicate name and a phone confirmation that shows the number of questions that will keep their answers. The [Questions page scenarios](../../apps/web/tests/questions-page.spec.ts) check that tags have no menu entry of their own, that every tag action sits beside its name, that answered, unanswered and tagged rows are easy to tell apart, and that a row keeps every field without horizontal scrolling at 360, 820 and 1440 px.

The [dashboard tests](../../apps/web/tests/outlook.spec.ts) check week navigation into Calendar, future tasks across years in Tasks, completed matches, series navigation, agenda copying, locked rows and partial failures. The [editor tests](../../apps/web/tests/planning-editors.spec.ts) cover weekly rules and subtasks. The [admin scenarios](../../apps/web/tests/admin-operations.spec.ts) exercise tag changes and selection resets. The [Settings link tests](../../apps/web/tests/settings-routes.spec.ts) reopen MCP and backup reviews without replaying a write. [OpenAI reviews](README.md#local-routes) depend on the panel shown.

The [Mail and OpenAI scenarios](../../apps/web/tests/mail-settings.spec.ts) check a failed refresh followed by a successful retry with an unsaved draft, Gmail watch controls, failure cards and the read-only OpenAI panel for an owner and a member. The [link checks](../../apps/web/tests/linked-text.test.tsx) keep unsupported addresses such as `ftp://www.example.invalid` intact as plain text.

The [task schedule scenarios](../../apps/web/tests/task-occurrences.spec.ts) distinguish occurrences with identical titles and verify that unmatched dates are read-only. They check the separate day action, unsaved edits, refresh of both sources, failed verification and the open schedule on the next date. The [event completion tests](../../apps/web/tests/event-completion.spec.ts) check the selected ID, stale versions, reopening and the remaining series. The [schedule connection tests](../../apps/web/tests/google-settings.spec.ts) exercise a second client with intercepted consent.

The [week scenarios](../../apps/web/tests/calendar-week.spec.ts) open Calendar on the current week without view tabs, choose and clear a day, keep that day after opening a record, and check the **Event**, **Task**, **Overdue** and **New** labels, the day counts and the shortcuts on a phone. They treat a task as new for two hours after its create entry in Activity. The [combined task scenarios](../../apps/web/tests/scheduled-items.spec.ts) compare the dashboard totals with **Calendar → Filters → Task dates → Next 7 days** and **All future**, check read-only dates and recovery after a failed schedule read, and open an overdue task from **Today** on a narrow screen. They also cover a lost response, stale edits and the review hint for a separate task beside a repeat.

The [interface guide](interface-guide.md) explains how the shell and shared controls map to daily work. The [shell tests](../../apps/web/tests/shell.spec.ts) check the sidebar and drawer, access to MCP and backups through Settings, the page trail, help, search and the separate overdue task link on Today. The [notification tests](../../apps/web/tests/notifications.spec.ts) cover incoming tasks and events, record links, read status, retries and titles containing HTML. They simulate permission decisions and system alerts, register the mobile worker and check that opening an alert preserves a draft. The [list scenarios](../../apps/web/tests/list-controls.spec.ts) check 320, 360, 375, 414, 768, 1024, 1279, 1280 and 1440 px, including an unbroken value and browser history. [Form tests](../../apps/web/tests/form-fields.test.tsx) cover searchable options, help associations and required fields.

The [pagination scenarios](../../apps/web/tests/pagination.spec.ts) check the page status (**Page N of M**, with `+` while the end is unknown), separate sizes for each list, saved preferences, keyboard focus, jumping on a 320 px phone and the last page after results shrink. They also cover agenda selection across pages, independent activity and detail lists and the position of the restore button when the last page has a single backup.

![Page status with the range, a progress bar and the nearby pages on a desktop](pagination.png)

![Previous and Next flanking the page status on a 360 pixel phone in dark mode](pagination-mobile.png)

The [record scenarios](../../apps/web/tests/record-details.spec.ts) exercise exact task-list matches, filtered return navigation, linked notes, event lookup outside the current month, read-only and missing records, editing, deletion and independent loading. The [layout checks](../../apps/web/tests/workspace-widths.spec.ts) verify aligned margins with both sidebar widths at 1920 and 2560 px and task field alignment from 320 to 1024 px.

The [action scenarios](../../apps/web/tests/record-actions.spec.ts) cover selecting rows, reading tooltips, returning to a filtered list, deferring by one day and confirming a single deletion. [Source checks](../../apps/web/tests/activity-source.spec.ts) follow a note through the log, the linked event and its history. [Icon tests](../../apps/web/tests/action-icon.test.tsx) exercise keyboard, mouse and long press. [Date checks](../../apps/web/tests/defer-day.test.ts) cover time zones, daylight saving transitions and all-day events.

## Chromium captures

![A host with no Google client explains what to set and offers no form on a phone](not-configured-mobile.png)

![Sign-in with Google](sign-in.png)

![Google connection and the redirect addresses to register in Settings](google.png)

![Today after signing in with Google integrations disconnected on a 360 pixel screen](start-mobile.png)

![First-use guidance for an empty Google Tasks list](welcome.png)

![Task, event and question totals, quick access and the week board in Today](today.png)

The [Today question scenarios](../../apps/web/tests/today-questions.spec.ts) check the three number groups, the bar for each of the last seven days, the lists of unanswered and recent questions, the links into Questions with the **Unanswered** filter and with the **Updated from** and **Updated to** dates for **Updated today**, **Last 7 days**, each bar and **All updated this week**, the board without Google and with a failed request, and the stacked groups on a 360 px phone.

The [recent update scenarios](../../apps/web/tests/recent-updates.spec.ts) check the short **Updated** mark on a task in Calendar, on a task chip and a question row in Today and on a question in Questions. They treat a record as updated for 2 hours, leave out a task or question that is new, and skip completed tasks.

![The Today overview with the Updated today and Last 7 days question numbers](today-questions.png)

![Today on a phone in dark mode with stacked groups and the question board](today-questions-mobile.png)

![The Notifications bell with two unread Gmail creations and links to their records](notifications.png)

![An event and a task in the notification list on a phone in dark mode](notifications-mobile.png)

![Task actions with the destination date visible in a tooltip](task-actions.png)

![All six actions for a repeating task on a 320 px phone](task-actions-mobile.png)

![Task edit page with the breadcrumb back to details on a tablet](task-edit-tablet.png)

![Reviewing a single recurring event before deletion in dark mode](event-delete-mobile.png)

![Task details alongside matching activity and a return link to Next 7 days](task-details.png)

The [formatted text checks](../../apps/web/tests/record-details.spec.ts) compare the task description with the original clipboard and editor values and check a narrow event table. The [question check](../../apps/web/tests/web.spec.ts) keeps the preview plain and blocks image requests in the full answer. The [inline edit checks](../../apps/web/tests/reading-edits.spec.ts) use a 360 px viewport to edit a date, reorder a list, check a table cell, filter and change rows, update JSON and verify the saved check after reloading. [Write checks](../../apps/web/tests/reading-writes.spec.ts) exercise checking and unchecking a sorted, filtered row, completion, conflicts, guest confirmation and undo with simulated providers.

![A formatted task with a checklist, an expanded JSON object and the original text controls](formatted-task.png)

![An agenda table, quote and long reference on a 320 pixel screen in dark mode](formatted-event-mobile.png)

![An edited answer with dates, progress across list and table checkboxes, and undo on a phone](reading-answer-mobile.png)

![Event facts and the related change log on a 360 px phone](event-details-mobile.png)

![Tablet event details with the second page of activity](event-details-tablet.png)

![Next 7 days counts a saved task and two scheduled dates from Google](scheduled-items.png)

![The day completion icon below the title of an overdue repeating task](task-day-action.png)

![Checking task schedules by date on a narrow screen](task-schedules.png)

![Reviewing selected tasks with independent deadlines](task-selection.png)

![A recurring series listed over 30 days](series.png)

![Weekly event options on a narrow screen](weekly.png)

![A subtask with a separate deadline](subtask.png)

![Questions with an unanswered count, answer previews, update sources and the tags panel](questions.png)

![Keyboard selection in existing tag suggestions while creating a question](tag-suggestions.png)

![Questions on a 360 pixel screen with the unanswered button, rows and a tags toggle](questions-phone.png)

![Question details with a formatted answer, tag links and activity for that question](question-details.png)

![The tags panel opened on a 360 pixel screen with counts and actions to view, edit or delete each tag](tags.png)

![Tag details with linked questions and the shared rename in Activity](tag-details.png)

![Tag deletion review with the number of affected questions on a 320 pixel screen](tag-delete-mobile.png)

![Activity rows with status buttons, a changes mark, outcome, source and time](activity.png)

[Activity comparison tests](../../apps/web/tests/activity-diff.spec.ts) use a rescheduled workshop and a deleted task. The [status button scenarios](../../apps/web/tests/activity-status-buttons.spec.ts) check from 320 to 1280 px that **Failed**, **Started**, **Succeeded**, **Cancelled** and **Changes only** each stay whole inside the bar, that nothing scrolls sideways, that a button without a count has the same room on both sides and that choosing a status shows its count.

![Changed fields on a workshop with original and new lines](activity-diff.png)

![Deleted task fields at 360 px in dark mode](activity-deletion-mobile.png)

![MCP endpoint and permission selection](mcp.png)

![Database backups with manual, uploaded and safety copies in Settings](backups.png)

![Manual backup confirmation showing that mail settings will be replaced](restore-mobile.png)

![Safety copy confirmation showing that current mail settings will stay unchanged](restore-records-mobile.png)

![Appearance, time zone and keyboard shortcuts in Preferences in the dark theme](settings-dark.png)

![Settings sections as one scrolling row of tabs with the open section in view on a phone](settings-mobile.png)

The [Settings layout scenarios](../../apps/web/tests/settings-layout.spec.ts) check the single row of tabs on a 360 px phone, that the open tab stays in view, and the side list on a desktop.

## Review a change

1. Run the [frontend checks](README.md#local-verification). Compare the synthetic captures in `apps/web/test-results` with these examples. For Settings, use the Chromium runs of **navigation and Google settings 1440**, **theme overrides** and **restore explains whether a copy includes settings**. When a tab, warning or action changes, refresh the affected images and check both restore variants. Keep private records and credentials out of screenshots.
2. Test keyboard navigation, reduced motion, both themes and 200% browser zoom. Review focus order in **Questions** and its tags panel, **Activity**, **Interaction details** and **Add details**. Check that the confirmation controls are reachable in narrow dialogs.
3. Test navigation, field labels and error messages with a screen reader. Try a disconnected account and a blocked clipboard. Automated checks cover only part of accessibility and device behaviour.

The backup tests use [synthetic file transfers and metadata](../../apps/web/tests/backup-fixture.ts). Chromium and Firefox expose the uploaded bytes to the test interceptor. WebKit exposes only the headers for file uploads. All three browsers check the downloaded bytes and the UI response to accepted and rejected files. See the [verification record](../verification.md) for database checks.

The mocked sign-in flow exercises browser navigation and rendering. It cannot establish that Google consent, a particular account or a public tunnel is configured correctly. Real provider access, physical devices, screen readers and system sleep need separate verification.
