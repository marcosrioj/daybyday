# Web interface visual review

The [browser suite](../../apps/web/tests/web.spec.ts) uses Playwright 1.66.1 with Chromium, Firefox and WebKit, an English interface and synthetic data. The preview intercepts API requests. See the [verification record](../verification.md) for the latest completed runs and environment. A [separate test](../../apps/web/scripts/live.mjs) uses Kestrel, PostgreSQL, temporary Firefox profiles and TLS verification.

| Scenario             | Local evidence                                                                                                                                                                                                                                                                                      | Scope                                                                                                                                                              |
| -------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| 360, 768 and 1440 px | Screenshots of the locked vault, first use, Today, editor, calendar, routines and backups. The document fits each width without horizontal scrolling.                                                                                                                                               | The 768 px scenario uses dark mode. The others use light mode. Visual review covers a sample.                                                                      |
| Keyboard and focus   | Enter saves a task. Escape dismisses the editor and returns focus to the title. Ctrl + K opens the search field with focus.                                                                                                                                                                         | Focus restoration runs before the dialog unmounts.                                                                                                                 |
| Legibility           | The [component test](../../apps/web/tests/web.test.tsx) checks 12 text and background pairs in each theme, 24 combinations in total. Text identifies conflicts and overdue tasks.                                                                                                                   | This covers part of WCAG 2.2 AA. Full accessibility testing remains outstanding.                                                                                   |
| Mobile navigation    | Keyboard access to **Menu**, the calendar views and the lock action at 375 × 760 and 812 × 375 px.                                                                                                                                                                                                  | The test uses a browser viewport, without a physical phone.                                                                                                        |
| Appearance           | Switching between **System**, **Light** and **Dark** updates the interface. A saved choice survives reload.                                                                                                                                                                                         | The test emulates system appearance and checks that **System** removes the override.                                                                               |
| Lists and settings   | Filter Google Tasks across pages, search run history, change a schedule preview and copy a local endpoint.                                                                                                                                                                                          | The clipboard test covers the denial path.                                                                                                                         |
| Enlarged text        | At 720 × 450 px, a 200% root font size stays within the viewport.                                                                                                                                                                                                                                   | Check native browser zoom separately.                                                                                                                              |
| Privacy              | Markup stays inert. The private test string stays out of Web Storage. Locking works across tabs and during a pending write.                                                                                                                                                                         | Session expiry and history restoration are simulated. The tests cannot establish forensic memory erasure.                                                          |
| MCP access           | The [settings scenarios](../../apps/web/tests/web.spec.ts) cover the automatic daily status key, clearing the dialog on dismissal, page hide and lock, the local setup hint, a configured remote MCP URL, permission selection, the masked one-time key, replacement, stale changes and revocation. | The browser uses simulated profiles without connecting to Cloudflare. [HTTP checks](../../tests/http_checks.py) cover the server and scoped tool calls separately. |
| Local workflow       | Completion, undo, editing, search without URL exposure and overlapping events                                                                                                                                                                                                                       | Component tests run in jsdom. The browser scenarios use no real provider credentials.                                                                              |

The 21 scenarios in each browser cover Google Tasks and Calendar with simulated responses, including disconnected accounts, writes, conflicts and read-only records. These Chromium screenshots show the English fixtures. Other captures remain in the temporary `apps/web/test-results` directory.

![Desktop unlock form and calendar illustration](unlock-desktop.png)

![Locked vault at a viewport width of 360 pixels](locked.png)

![First-use guidance for an empty Google Tasks list](welcome.png)

![Today at 1440 pixels with Google Tasks and overlapping calendar events](today.png)

![Settings with the dark theme selected](settings-dark.png)

## Review a change

1. Run the [frontend checks](README.md). Compare the captures with these examples. Use a test installation with synthetic content for every screenshot.
2. Switch system themes, enable reduced motion and test 200% browser zoom. Use only the keyboard to open navigation, edit, save, return and lock.
3. Review headings, button names, notices and validation messages in Orca or VoiceOver. Verify that the lock remains accessible in dialogs. Physical screen reader and Mac testing remain outstanding.
4. For a manual sleep test, open the editor in two tabs, suspend the machine longer than the idle timeout, then resume. Check that the web interface requires the passphrase before reading further data.

## Second factor

The [optional HTTPS test](../../apps/web/live.sh) runs Chromium in addition to Firefox on Linux. The test installs its disposable CA only in isolated NSS databases. Chromium uses a temporary home directory. The [WebAuthn test](../../apps/web/scripts/second-factor.mjs) uses a virtual CTAP2 authenticator with discoverable credentials and user verification.

The sequence covers registration after passphrase verification, locking, refusal without an authenticator response, two-factor unlock, removal and a final unlock with the passphrase. [Component tests](../../apps/web/tests/web.test.tsx) also reject an unexpected relying party or a request that lacks mandatory user verification. Verification with a physical USB key, biometrics or a Mac platform authenticator is still pending.

## HTTPS test record

An additional Firefox run on Linux used the published Docker image, a private test profile and a fresh vault with a temporary CA. The masked key from **Save your MCP key** allowed cookie-free tool discovery for `today_get` only. The key stayed out of Web Storage and the dialog stayed closed after reload. After locking, the same request returned HTTP 401.

On December 17, 2026, both browser stages of [tests/native.sh](../../tests/native.sh) passed on Linux amd64 with the production frontend build, Kestrel and local PostgreSQL. Firefox unlocked the vault, captured a task, simulated a routine with a new receipt, refused access from another profile and confirmed locking across two tabs. Chromium registered a virtual authenticator, confirmed HTTP 401 for a passphrase without the second factor, unlocked with both factors, removed the registration and unlocked again with the passphrase. The test installation and CA trust were temporary. This native test ran independently of Docker and external providers.

On December 17, 2026, all ten Vitest cases, the Canadian English locale check, lint, type checking and the production build passed. The earlier lockfile installation and npm audit reported no known vulnerabilities at the time of that check.
