# Web app

The web app is a React and TypeScript application in [apps/web](../../apps/web), built by Vite and served by the host. Text is Canadian English. [Daily use](../business/README.md) describes what people do with it.

## Structure

| Folder                                        | Contents                                                                                                                       |
| --------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------ |
| [src/app](../../apps/web/src/app)             | Shell, navigation, search and page selection                                                                                   |
| [src/domains](../../apps/web/src/domains)     | One folder for each area: planning, questions, activity, messages, sms (what only a phone has), settings, security and admin   |
| [src/platform](../../apps/web/src/platform)   | The HTTP client, the generated contract and what the browser knows about [providers](../../apps/web/src/platform/providers.ts) |
| [src/providers](../../apps/web/src/providers) | Session, preferences and queries                                                                                               |
| [src/shared](../../apps/web/src/shared)       | Controls, layouts, dates, lists and text rendering                                                                             |
| [dev](../../apps/web/dev)                     | The demo with sample data                                                                                                      |

## Rules

- **Same for everyone.** Show a page or button by role only for [Admin](../operations/admin.md). The server refuses the request anyway.
- **Provider-neutral.** Take names and capabilities from `GET /api/integrations`. Keep addresses and marks of a provider in `providers.ts` and `sign-in.tsx`.
- **Use the shared parts.** Lists, filters, dialogs, form fields, pagination and states each have one implementation in `src/shared/ui`. Every section of a details page starts with a [SectionTitle](../../apps/web/src/shared/ui/section-title.tsx), with an icon of its own.
- **Explicit changes.** Opening a link never changes anything. Deleting, bulk changes and restoring ask for confirmation. A change to several records is one batch request from the [batch dialog](../../apps/web/src/shared/ui/batch-dialog.tsx).
- **Undo.** Pass the answer of a write to [useUndo](../../apps/web/src/domains/planning/undo.tsx). It undoes the operation that the server named, so everything the write changed goes back. A second write with the old values would leave the rest, such as the next date of a repeating task.
- **States.** Tell loading, empty, failed and read-only apart. Show a dash for a count that is not known.
- **Errors.** Map the stable code to text in [api.ts](../../apps/web/src/platform/api.ts). Never show a server diagnostic.
- **Encryption.** A page that shows questions, answers or what quotes them carries [EncryptionNote](../../apps/web/src/domains/settings/encryption-notice.tsx), which says how they are kept and leads to the key. Say only what the [guide](../security/encryption.md#who-can-read-them) says.
- **Text from people and email** is rendered as text or safe Markdown, never as HTML.
- **Layout.** Pages work from 320 px wide, by keyboard, and in light and dark themes with sufficient contrast. The colours and sizes are tokens in [app.css](../../apps/web/src/css/app.css).
- **Touch.** A tap answers at once, also while an earlier change is being saved. For a text, [useReadingWrite](../../apps/web/src/shared/lib/reading-write.ts) shows the change and sends one write at a time. Nothing that appears during a save, such as "Saving…", may move what is under the finger. Give a new control at least 44 px on a touch screen.
- **Messages.** Offer an action only when the account can do it, from [useMessages](../../apps/web/src/domains/messages/use-messages.ts), and never ask which provider it is. Show the account and the recipients before anything goes out. Never call a message delivered before a carrier reports it, and never read. Keep **Unread**, which belongs to DayByDay, apart from the read status of a mailbox. What a message suggests shows the value of now beside the new one, and waits for a tap. Name the user in everything that another person reads, never DayByDay.
- **[Reprocessing](../integrations/messages.md#reprocess-messages).** The browser sends one confirmed request per selection. Keep mailbox IDs, the page token and results out of the address. Do not retry automatically. The activity view reads the saved steps from the change entry without calling the mailbox or OpenAI.
- **Words that somebody agrees to** have a version, and the server refuses another one. For text messages they are in [sms-notice.ts](../../apps/web/src/domains/sms/sms-notice.ts), with the same words in the [guide](../integrations/sms.md#text-another-person). For saving email they are in [mailboxes.tsx](../../apps/web/src/domains/settings/mailboxes.tsx), and for reading by OpenAI in [message-ai-form.tsx](../../apps/web/src/domains/settings/message-ai-form.tsx). A change of the words needs a new version there and on the server.
- **What somebody types stays.** A background refresh or a newer version from another place never replaces it. Say what changed, and let the person choose.
- **Privacy.** Keep search text, drafts and credentials out of the address and out of browser storage.

## Routes

The [router](../../apps/web/src/shared/lib/route.ts) uses the address fragment, so Back, reload and bookmarks work.

| Page     | Examples                                                                                                                                                                                                                                                                                                               |
| -------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Today    | `#/today`, `#/today/task/new`, `#/today/task/view/{listId}/{taskId}`                                                                                                                                                                                                                                                   |
| Calendar | `#/calendar/week/2026-12-18`, `#/calendar/tasks/overdue`, `#/calendar/day/2026-12-18/view/{eventId}`                                                                                                                                                                                                                   |
| Memory   | `#/questions/new`, `#/questions/view/{id}`, `#/questions/tag/view/{tagId}`                                                                                                                                                                                                                                             |
| Messages | `#/messages`, `#/messages/reprocess` with optional `/{channel}/{messageId}`, `#/messages/view/{conversationId}` with `/reprocess/{messageId}`, `/link`, `/person`, `/reply/{messageId}`, `/forward/{messageId}` or `/draft/{draftId}`, and `/messages`, `/messages/text` or `/messages/email` after a task or an event |
| Activity | `#/activity/view/{interactionId}`                                                                                                                                                                                                                                                                                      |
| Settings | `#/settings/integrations`, `messages` with `/sms`, `/ai` or `/activity`, `mcp`, `encryption`, `backups`, `privacy`, `preferences`                                                                                                                                                                                      |
| Admin    | `#/admin/overview`, `people`, `variables`, `storage`, `openai`, `sms`                                                                                                                                                                                                                                                  |

Add `/edit` to a record for its editor. A task is found by its ID alone, because the list in its address is where it was when the link was made. **Memory** is the name of the page and of the [module](../architecture/README.md#who-owns-what) behind it. Its records are questions, so the addresses, the routes and the buttons say question.

The [privacy statement and the terms of service](../security/privacy.md) have public addresses, `/privacy` and `/terms`. They open with or without a session, also from a link on another site. [public-page.tsx](../../apps/web/src/domains/settings/public-page.tsx) shows them, the [build](../../apps/web/vite.config.ts) writes each one as an HTML file that can be read without scripts, and [PublicPages.cs](../../dotnet/DayByDay.Api.Host/Configuration/PublicPages.cs) serves the files.

## Admin pages

[AdminPage](../../apps/web/src/domains/admin/admin.tsx) defines the order, icon, title and description of the [six tabs](../operations/admin.md). Keep every destination visible. The navigation fits in two rows on narrow screens. Mark the current page with `aria-current` and keep navigation separate from actions that write data.

Use `SectionTitle` for each panel and the shared search, filter, pagination and confirmation controls. [VariableList](../../apps/web/src/domains/admin/variables.tsx) renders the same settings on Variables, OpenAI and SMS. Keep editors mounted while filtering, key each by its variable name and preserve drafts across refreshes. A changed value needs an explicit choice before saving.

## Run and test

```sh
cd apps/web
npm ci --strict-peer-deps
npm run dev
```

The demo opens at `http://127.0.0.1:5173/`. It keeps sample records in memory and needs no backend. Open [Admin](http://127.0.0.1:5173/#/admin/overview) for sample accounts, storage, a selection of variables and simulated services. Reloading resets the demo. Signing in, connecting an account and MCP need the installed host.

```sh
npm run lint
npm run locales:check
npm run typecheck
npm test
npm run build
npx --no-install playwright install chromium firefox webkit
npm run e2e
```

Browser tests run the production build and answer every API request with synthetic data. Screenshots go to `test-results`, which Git ignores. WebKit also needs system libraries, which `npx playwright install-deps webkit` installs as an administrator.

## Update the API contract

Build the backend in Release, then run these from the repository root and review both diffs.

```sh
ENV_EXPORT_SCHEMA="$PWD/docs/backend/openapi.json" dotnet test tests/DayByDay.Common.Infrastructure.Test.IntegrationTest \
  -c Release --no-build --filter FullyQualifiedName~OpenApiTests
npm --prefix apps/web run api:generate
npm --prefix apps/web run typecheck
```

Update the [types](../../apps/web/src/shared/types/contracts.ts), the client, the demo and the tests with it.
