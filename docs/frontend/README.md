# DayByDay web interface

The HTTPS host serves the [frontend build](../../apps/web/), REST endpoints and SignalR from the same origin. The frontend uses local assets and has no external sign-in, analytics, CDN or service worker. Daily planning works without an internet connection while the local services and PostgreSQL are running.

## First use

1. Follow the [installation guide](../operations/README.md) and open the trusted local HTTPS address. Under **Create my vault**, enter the setup code and the recovery key from [`show-key`](../../README.md#create-my-vault). Enter the kit passphrase only in the terminal. Before registration, you can [generate a new code or recovery kit](../operations/README.md#setup-code-and-recovery-key). Choose a unique vault passphrase of 16 to 256 characters with at least six distinct characters. Repeat it and select **Create and open**. **Save your MCP key** shows the new [counts-only key](../integrations/mcp.md#first-vault-key) once. It has no automatic expiry. Replace or revoke it under **Settings → MCP access**.
2. On **Today**, select **Check backup folder**. Verify the host path, choose **Back up now** and wait for completion. Select **Rehearse recovery**, choose the backup and follow the [recovery procedure](../operations/recovery.md) to check the signature and test a restore in the terminal. The browser never receives the age identity. The backup status tracks creation separately from verification and restoration.
3. Return to **Today**, enter a title in **Add a task…** and press Enter. This creates a task for the displayed day. **Inbox** creates an undated task. Select the title to edit details, add an optional time or inspect **Version history**. Under **Tasks**, filter by list or state. The circle completes or reopens a task. After changing completion or deferring a non-recurring task, you have ten seconds to select **Undo**.
4. Open **Calendar** to create local events. Leave the time empty for an all-day event. From a task, **Block time** copies its title into a new event for you to review and save. Subsequent changes are independent. Editing a recurring event affects the entire series. The server advances a recurring task on its first completion. Archive the active task to stop the recurrence.
5. In **Routines**, choose **Simulate** and review the result in **Runs**. Edit a routine to set the frequency, time and time zone or enter a cron expression. Use **Preview next five times** before enabling the routine. **Run now** asks for confirmation. Review proposed deadlines under **Runs → Awaiting approval** before approving them.
6. In **Settings**, choose **System**, **Light** or **Dark** above the tabs. Set the display time zone under **Preferences** and the idle timeout under **Security**. The lock button closes the vault in every tab. Host processes keep running. **Integrations** describes optional terminal checks and leaves provider accounts disconnected.
7. For an optional MCP client, open **Settings → MCP access**. Choose just the [permissions](../integrations/mcp.md#permission-scopes) the client needs and an expiry. Re-enter the vault passphrase to generate, replace or revoke the single active key. Save a new key in the client's private credential store when it appears. You cannot display it again. Keep routine approval and rejection in the web interface.
8. Under **Connect an MCP client**, use **Local endpoint** for this computer. For remote access, review the [Cloudflare Tunnel guide](../integrations/cloudflare-tunnel.md) before following the setup hint. Once configured, the panel shows the public MCP URL. Check connector health in the terminal. Unlock the vault and manage keys only in the local app.

## Workspace and themes

The vault screen pairs the form with a [calendar illustration](../../apps/web/src/shared/ui/planner-blueprint.tsx) on wide screens. After unlock, the sidebar keeps the current page, search, notifications and lock controls together. At 860 px and below, **Menu** opens the page list. Search, notifications and lock remain in the top bar. Escape closes the menu and returns focus to its button.

- **Today** shows due, overdue and high-priority tasks alongside today's calendar and routines. Text labels identify conflicts, deadlines and priority. Open **Calendar** to switch between a 30-day list, a single day and a week.
- Press Ctrl + K or Command + K to search. Search text stays out of the URL. **Inbox**, **Tasks**, **Notes** and search show up to 25 results at a time. Changing the filter returns to the first page. **Load more for search and calendar** fetches another batch of records.
- **Runs** combines a local text filter with approval status. Check a routine's next five occurrences again after changing its schedule. In **Settings**, copy an endpoint or command with its copy button. If clipboard access fails, select the displayed text and copy it manually.
- **System** follows the browser colour scheme. **Light** and **Dark** override it for this browser, including on the locked screen. The [local startup script](../../apps/web/public/theme.js) applies a saved choice before the interface renders. With storage disabled, a selection lasts for the current page.

## Implementation and maintenance

- [src/app](../../apps/web/src/app/) binds navigation to the session. [src/domains](../../apps/web/src/domains/) contains security, planning, automation and settings. [src/providers](../../apps/web/src/providers/) manages preferences, queries and session lifecycle. [src/shared](../../apps/web/src/shared/) contains layouts, controls, constants, types, date helpers and real-time invalidation.
- Follow task creation from `Capture` in [rows.tsx](../../apps/web/src/domains/planning/rows.tsx) through `createItem` in [items.ts](../../apps/web/src/domains/planning/items.ts) and `saveItem` in the [HTTP client](../../apps/web/src/platform/api.ts). Retries reuse the draft UUID until the title changes. POST creates the first version. PUT requires the version read by the client. The write returns an ID. TanStack Query refreshes the record through a separate read. On HTTP 409, refresh and review the conflict.
- SignalR notifications invalidate queries without sending titles or note text. The HTTP read supplies the current state. Search runs locally over loaded pages of 200 items, including notes and descriptions. Select **Load more for search and calendar** before looking for older records. The calendar and task list also depend on loaded pages.
- Write visible text, accessible names, errors and test fixtures in English. Map stable API error codes to safe messages in the HTTP client. Keep server diagnostics out of the UI. Render private content as text and preserve it in the language entered by its owner.
- The [preferences provider](../../apps/web/src/providers/preferences.tsx) uses `react-intl` with Canadian English (`en-CA`) for dates, times and numbers. The default time zone is `America/Vancouver`. Each routine has its own time zone. The browser stores `dbd.zone` and an explicit `dbd.theme` override. Choosing **System** removes the override. The provider ignores and removes the obsolete `dbd.locale` preference.
- Locking clears the query cache, unmounts forms, closes connections and aborts requests. A hidden tab shields private content until it can recheck the session. Browsers and garbage collectors cannot guarantee physical memory erasure. If the web interface cannot confirm a server lock, check the host and run `./daybyday lock` locally.

## Design references

- MrPresetsBuilder2 `82ee55de1e1a12f3c081005c8fcc979818953eb3` supplied the layout and control patterns. The review covered `apps/web/app/globals.css`, `page.tsx`, `shared.tsx`, `Settings.tsx`, `theme.ts` and `Pedal.tsx`. The [navigation](../../apps/web/src/app/navigation.tsx), [controls](../../apps/web/src/css/controls.css), filters, tabs and compact status labels use those patterns for planning and vault actions.
- DayByDay keeps its golden sunrise and [Rubik](../../apps/web/public/Rubik-OFL.txt) wordmark. The [design tokens](../../apps/web/src/css/app.css) combine dark green text, blue actions, [Sora](../../apps/web/public/Sora-OFL.txt) headings and [Manrope](../../apps/web/public/Manrope-OFL.txt) body text. The application bundles the fonts and Lucide icons locally.
- Querify `c4b753f77641529bdbc0c8c40de36fb7c1dbaabd` informed [page layouts](../../apps/web/src/shared/layout/page-layouts.tsx), first-use guidance and display preferences. Marcos Lima `fc17d2300182d43e825e6263256b075e0c3d27fd` informed the original typography, gold accents and mobile navigation.

## Local verification

The [daybyday-web package](../../apps/web/package.json) uses Node 24.15.0 and npm 11.12.1. The lockfile pins [React and React DOM](https://react.dev/versions) 19.3.1, Vite 8.4.4, Tailwind 4.3.5, SignalR 11.0.0 and TypeScript 5.9.3. The openapi-typescript 7.13.0 generator requires TypeScript 5.x. Strict dependency resolution rejected TypeScript 6.0.3 with this generator.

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

The locale check verifies the initial HTML language, the formatter locale and the absence of the old language selection code. Review new copy manually. The browser tests start a loopback preview and intercept API requests with synthetic data. Use the HTTPS installation for daily work. Browser binaries require compatible system libraries. On Linux, review missing system libraries locally with `npx --no-install playwright install-deps --dry-run chromium firefox webkit` from `apps/web`.

For the real host test, follow the [native test prerequisites](../execution-guide.md). Build the backend in Release and the frontend in production mode. Run the following command from the repository root.

```sh
ASPNETCORE_WEBROOT="$PWD/apps/web/dist" DAY_BROWSER_TEST="$PWD/apps/web/live.sh" tests/native.sh
```

The test uses two Firefox profiles and a separate Chromium profile on Linux. NSS `certutil` trusts the temporary test CA in isolated profiles. TLS verification stays enabled. See the [visual review](visual.md) for screenshots and test limits.

## Update the API contract

With the solution built, run `DAY_EXPORT_SCHEMA="$PWD/docs/backend/openapi.json" tests/native.sh` from the repository root. The test reads the OpenAPI document through an authenticated session using synthetic data. Review the changes to [openapi.json](../backend/openapi.json). From `apps/web`, run `npm run api:generate` and `npm run typecheck`. The [generated types](../../apps/web/src/platform/openapi.ts) supply both read and write contracts. The [frontend mappings](../../apps/web/src/shared/types/contracts.ts) narrow enums, numbers and response fields to match server output. Update the generated types, HTTP client and tests together.

## Second factor

Open **Settings → Security → Second factor**. The [WebAuthn guide](../security/webauthn.md) covers preparation, registration, revocation and recovery. The [browser adapter](../../apps/web/src/platform/webauthn.ts) checks the localhost relying party ID and requires user verification before parsing [registration](https://developer.mozilla.org/en-US/docs/Web/API/PublicKeyCredential/parseCreationOptionsFromJSON_static) and authentication options. The browser [sends the credential response as JSON](https://developer.mozilla.org/en-US/docs/Web/API/PublicKeyCredential/toJSON) without writing it to page storage.
