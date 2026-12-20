# DayByDay

A personal planner for one computer. Open [DayByDay](https://localhost:7443/) directly, without a login. Tasks live in Google Tasks and events in the primary Google Calendar. Questions, answers, tags and activity history live in a local PostgreSQL database.

## Start here

1. Run `./setup.sh` in a terminal from this checkout on Linux or macOS. Enter the Gmail address you intend to connect. Follow the [installation and HTTPS instructions](docs/operations/README.md). For an existing installation, follow the [update instructions](docs/operations/README.md#daily-operation) to preserve your records.
2. Open [localhost](https://localhost:7443/). Follow the [Google Cloud checklist](docs/integrations/google-calendar.md) to connect Calendar and Tasks in **Settings**. You can manage local settings without Google.
3. Open [Questions](docs/business/questions.md) to record preferences, tag answers and flag unanswered questions. Grant an assistant `knowledge:read` if it should consult those answers before decisions.
4. To use an automated client, set its permissions in **Settings** and copy its [MCP key](docs/integrations/mcp.md) once. The optional [Docker tunnel](docs/integrations/cloudflare-tunnel.md) serves MCP at the HTTPS hostname and accepts authenticated [Gmail notifications](docs/integrations/gmail.md#receive-new-email) at `/api/mail/push`. Leave **Path** empty in Cloudflare. Review interactions in **Activity** or through the [local API](docs/backend/README.md).
5. In **Settings → Backups**, [save, download or restore local records and settings](docs/operations/recovery.md#restore-from-settings). Keep downloaded files private.

Anyone who can reach the local app from this computer can use it, including connected Google data and MCP controls. Local data, credentials and exports are stored in plaintext. Keep the computer, Docker and the installation directory private. Read the [security model](docs/security/README.md).

## Development

See [all guides](docs/README.md), [agent instructions](AGENTS.md), [frontend development](docs/frontend/README.md), [debugging with VS Code or Rider](docs/execution-guide.md#debug-the-net-projects) and [local checks](docs/quality/local-verification.md).
