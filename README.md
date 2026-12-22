# DayByDay

A single-owner planner hosted on your computer. [Sign in with Google](docs/frontend/README.md#sign-in-and-sign-out) at [localhost](https://localhost:7443/) or through an [optional browser tunnel](docs/integrations/cloudflare-tunnel.md#enable-browser-access). Tasks, events, questions, answers, tags and activity history live in local PostgreSQL, and attachments and backups in a local S3-compatible object store. Google Tasks and Calendar are an optional import and two-way sync. The owner runs the installation from [Admin](docs/operations/admin.md).

## Start here

1. Run `./setup.sh` in a terminal from this checkout on Linux or macOS. Enter the Gmail address you intend to connect. Follow the [installation and HTTPS instructions](docs/operations/README.md). With an existing Docker tunnel or a new one added via `--cloudflare`, setup enables `daybyday.marcoslima.ca` by default. Use `./setup.sh --no-web` to keep browser access local. For an existing installation, follow the [update instructions](docs/operations/README.md#daily-operation) to preserve your records.
2. Follow the [Google Cloud checklist](docs/integrations/google-calendar.md) and give the host its Web client with `./daybyday google configure --client FILE` and `./daybyday up` ([settings the host reads](docs/operations/README.md#give-the-host-its-settings)). For remote sign-in, [publish the hostname and register its callback](docs/integrations/cloudflare-tunnel.md#enable-browser-access). Sign in with the installed owner account, then approve Tasks and Calendar in **Settings → Google**. [Recover a damaged client locally](docs/operations/recovery.md#recover-google-sign-in). For mail sorting, set the one [OpenAI Platform key](docs/integrations/openai.md) with `./daybyday openai configure --model MODEL`.
3. Open [Questions](docs/business/questions.md) to record preferences, tag answers and flag unanswered questions. Grant an assistant `knowledge:read` if it should consult those answers before decisions.
4. To use an automated client, set its permissions in **Settings** and copy its [MCP key](docs/integrations/mcp.md) once. The optional [Docker tunnel](docs/integrations/cloudflare-tunnel.md) serves MCP at the HTTPS hostname and accepts authenticated [Gmail notifications](docs/integrations/gmail.md#receive-new-email) at `/api/mail/push`. Leave **Path** empty in Cloudflare. Review interactions in **Activity** or through the [local API](docs/backend/README.md).
5. In **Settings → Backups**, [save, download or restore local records and settings](docs/operations/recovery.md#restore-from-settings). Keep downloaded files private.
6. Open [Admin](docs/operations/admin.md) (owner only) to change sign-up, member limits, assistant access and Google sync without a restart, to manage people and to check the [object store](docs/backend/object-storage.md) that holds attachments and backups.

Use **Sign out** to end this browser session. Local data, credentials and exports are stored in plaintext. Keep the computer, Docker and the installation directory private. Read the [security model](docs/security/README.md).

## Development

See [all guides](docs/README.md), [agent instructions](AGENTS.md), [frontend development](docs/frontend/README.md), [debugging with VS Code or Rider](docs/execution-guide.md#debug-the-net-projects) and [local checks](docs/quality/local-verification.md).
