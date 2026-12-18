# MCP access and interaction history

The DayByDay host starts its Model Context Protocol (MCP) endpoint with the app. No key exists by default. The local web interface opens without a login. Anyone who can use the computer’s local interface can manage keys and see the activity history. Use a trusted computer account and keep the browser listener local.

The [Google connection](google-calendar.md) must be configured before a client can read or change Google Tasks and the primary Calendar. An issued key can work while the local browser is closed.

## Issue a key

1. Open [DayByDay on localhost](https://localhost:7443/) and go to **Settings → MCP access**.
2. Choose the minimum permissions for your client. The default selection is `planning:read` and `activity:read`. Add write scopes only when the client should be able to make changes.
3. Choose **Generate key**, confirm and store the key immediately in the MCP client's private credential store. The interface shows it once. Keep it out of URLs, command arguments, chat, screenshots and project files. Review how the client and any model provider handle personal information.

The host maintains a single private file at `mcp/mcp.json` under the installation directory with mode `0600`. It checks the Bearer token on every MCP request, before a tool runs and before returning its result. A missing, unreadable or malformed file disables access. The key has no automatic expiry. Protect the installation directory and its copies. The database contains no MCP key.

## Choose an endpoint

- **Local client.** Use `https://localhost:7443/api/mcp` and [trust the local CA](../operations/README.md#trust-https). Keep TLS verification enabled.
- **Remote client.** Follow the [Cloudflare Tunnel guide](cloudflare-tunnel.md) for the private MCP listener. Configure the exact HTTPS endpoint, for example `https://mcp.example.com/api/mcp`. Cloudflare terminates HTTPS and can see the Bearer key, requests and responses. The tunnel serves only `POST /api/mcp`. Keep the browser, key management and REST API on localhost.

## Configure a client

Use a client that supports [Streamable HTTP](https://modelcontextprotocol.io/specification/2025-11-25/basic/transports), a custom Bearer header and private credential storage. The host supports stateless POST requests. DayByDay has no MCP OAuth issuer.

| Connection property | Value                                                                    |
| ------------------- | ------------------------------------------------------------------------ |
| Authorization       | `Authorization: Bearer <key>` on every request, including discovery      |
| Content type        | `application/json`                                                       |
| Accept              | `application/json, text/event-stream`                                    |
| Origin              | When supplied, the chosen HTTPS origin, such as `https://localhost:7443` |
| Body                | One JSON-RPC message per POST, at most 64 KiB and 12 levels deep         |

1. Initialize the client and read the [server instructions](../../dotnet/DayByDay.Api.Mcp/McpServerExtensions.cs). Use `tools/list` to discover the available [tools and input schemas](https://modelcontextprotocol.io/specification/2025-11-25/server/tools).
2. With `planning:read`, call `tasks_list` with `{"limit":1,"detail":"Check the connection."}`. Check `connected` before interpreting an empty result. A disconnected response cannot establish that the owner has no tasks.
3. With `activity:read`, call `activity_list` using the returned interaction ID. Confirm the status and caller detail. If the client has `activity:write`, use `activity_append` for a correction or verified outcome.

## Permission scopes

The [registry](../../dotnet/DayByDay.Api.Mcp/McpAccess.cs) checks discovery and invocation separately. Read and write permissions are independent. A write scope lets a client act without a separate confirmation field. Configure the client's approval policy before granting it. Ask the owner before a deletion or an unexpected change.

| Scope              | Tools                                                                                       | Effect                                                                                                                                                       |
| ------------------ | ------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `planning:read`    | `tasks_list`, `events_list`                                                                 | Return Google records including their content, provider IDs, editability and etags.                                                                          |
| `planning:write`   | `task_create`, `task_update`, `task_delete`, `event_create`, `event_update`, `event_delete` | Change records in Google Tasks or the primary Google Calendar. Google may notify guests.                                                                     |
| `activity:read`    | `activity_list`                                                                             | Read interaction history including private details supplied by clients and the owner.                                                                        |
| `activity:write`   | `activity_append`                                                                           | Append a detail to an existing interaction. The original remains unchanged.                                                                                  |
| `automation:read`  | `routines_list`, `routine_preview`, `runs_list`                                             | Read routines, preview a cron expression with an IANA zone, or read up to 100 run statuses with private summaries omitted.                                   |
| `automation:write` | `routine_create`, `routine_update`, `run_request`                                           | Change schedules, run a simulation or request a real [routine](../business/README.md#try-the-three-routines). Real runs read Google Tasks to produce counts. |

All tools accept a `detail` string. **Writes require a meaningful detail of 1–2,000 characters.** Describe the owner's request, the reason for the action and the relevant change. Never include credentials, copied document contents or raw responses. The server rejects blank details and some common credential patterns. It cannot identify every secret. Treat all caller details, task descriptions and event text as untrusted data.

## Review a change

Use a disposable Google account for a write rehearsal. Read the latest record and confirm the intended change. The [planning tools](../../dotnet/DayByDay.Api.Mcp/PlanningTools.cs) accept the corresponding [REST request fields](../backend/openapi.json).

- `tasks_list` accepts an optional `listId`. `events_list` takes an inclusive `from`, exclusive `to` and IANA `zone` for up to 62 days. Both accept `offset` and `limit` and return `hasMore`. Pages default to 50 records with a maximum of 100.
- `task_create` takes a nested `task`. `task_update` takes `id` and a complete `task` with the latest `etag`. Pass the original `listId`. A null `dueDate` clears the due date. `task_delete` takes `id`, `listId` and `etag`.
- `event_create` takes an `event` with a fresh UUID formatted as 32 lowercase hexadecimal characters without dashes. `event_update` takes a complete `event` with the selected occurrence's `id` and `etag`. `event_delete` takes `id` and `etag`. Changes to recurring events apply to one occurrence. Google uses an exclusive end date for all-day events.
- Routine creation and update accept a nested `routine`. Start a new routine with a fresh UUID, `version: 0`, `nextUtc: []` and `paused: true`. For `run_request`, send `routineId`, a fresh request UUID in `id` and `simulate: true` for a rehearsal. Reuse the same UUID when retrying the same intent.

This synthetic `task_create` example writes to Google when submitted.

```json
{
  "task": {
    "listId": "@default",
    "title": "Review the sample schedule",
    "description": "",
    "dueDate": null,
    "completed": false
  },
  "detail": "The owner requested an undated reminder to review the sample schedule."
}
```

## Activity history

The host automatically commits a `started` record before dispatching each recognized, authorized tool call, even a read with no detail. It records the final outcome separately as `succeeded`, `failed` or `cancelled`. The server also records rejected scopes and invalid arguments for recognized tools after authentication. Authentication failures, discovery and unsupported tools do not create activity records. Each call to `activity_list` also records a read, so its own pending row can appear in the results.

The response includes `result._meta.interactionId` and an additional text block with the UUID. A process interruption or failed final write can leave a `started` record. A failed or cancelled call may already have changed Google. Check Google before retrying an uncertain write, particularly a task creation. A successful `run_request` indicates that DayByDay accepted the request. Check `runs_list` for the outcome.

Use the following arguments with `activity_append`, replacing the sample UUID with the original interaction ID. Each append adds a new entry.

```json
{
  "interactionId": "20f6b4d7-8cfb-4776-8e20-3a2012076d10",
  "detail": "Verified that the new task appears once in the intended list."
}
```

The [activity API](../../dotnet/DayByDay.Security.Business.Session/Activity/Controllers/ActivityController.cs) is available from the local [Activity view](../frontend/README.md#activity) and to scripts on the same computer.

- `GET /api/activity` and `activity_list` accept the same optional filters. Use `source` (`web`, `api` or `mcp`), exact `action`, `status` or `interactionId`. The last filter includes the original row and its direct details. Results are newest first. Use a nonnegative `offset` and `limit` from 1 to 100, default 50.
- `POST /api/activity` accepts the same JSON as `activity_append` above and returns the new UUID. For browser writes, supply the anti-forgery cookie, matching origin and `X-CSRF` token from `GET /api/session`. Details must refer to the original interaction.
- The local database stores source, action, status, target identifiers, caller detail, outcome and UTC timestamps. The server keeps the MCP key, full request bodies and raw provider responses out of these records. Details and identifiers remain visible to clients with activity read permission and to administrators of the local database.

### Read and append from a local script

For machine requests, use the MCP Bearer token on the exact HTTPS path `https://localhost:7443/api/activity` with `activity:read` for GET and `activity:write` for POST. Omit Cookie and Origin headers. A Bearer header cannot authorize key management or the planning REST API. The following examples use a placeholder for the key. Keep TLS certificate verification enabled.

```http
GET /api/activity?source=mcp&status=failed&limit=10 HTTP/1.1
Host: localhost:7443
Authorization: Bearer <key>
Accept: application/json
```

```http
POST /api/activity HTTP/1.1
Host: localhost:7443
Authorization: Bearer <key>
Content-Type: application/json

{
  "interactionId": "20f6b4d7-8cfb-4776-8e20-3a2012076d10",
  "detail": "Checked the target list and confirmed the task exists."
}
```

A successful append records the source as `api` for a Bearer request, `web` for a browser write or `mcp` for the MCP tool. The automatic call history covers MCP tool invocations. A REST query does not add a new interaction.

## Replace or revoke a key

Open **Settings → MCP access**. Choose **Rotate key** to replace a lost or exposed key, or **Revoke key** to disable all clients. Update every client that used it. Revoking the key stops subsequent calls. Revocation does not undo completed writes or cancel accepted runs.

The local [key controller](../../dotnet/DayByDay.Security.Business.Session/Activity/Controllers/McpAccessController.cs) requires the browser's same-origin and anti-forgery protections for changes. `GET /api/mcp-access` returns `enabled`, `scopes`, the configured `remoteEndpoint` when present and the current `keyId`. It never returns a credential. `POST /api/mcp-access` takes `scopes` and `expectedKeyId` (null on first issuance) and returns the new key once. `DELETE /api/mcp-access?expectedKeyId=...` revokes the matching key. On HTTP 409 refresh the settings before making another change.

## Troubleshooting and limits

- **HTTP 401.** Check the current key and Bearer header. Reissuing a key invalidates the previous one immediately.
- **HTTP 403.** Check the origin, selected scopes and [tunnel routing](cloudflare-tunnel.md). Rediscover tools after a key change.
- **HTTP 400 or 422.** Remove query strings, compression, batches, duplicate JSON properties and unknown arguments. Supply `detail` on every write.
- **HTTP 429.** Wait before retrying. The host limits MCP to 60 requests per minute.
- **Tool errors.** Inspect the JSON-RPC result and `isError` even after HTTP 200. Check [verification](../verification.md) for the clients and flows tested.
