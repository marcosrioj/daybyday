# MCP access

The local Model Context Protocol (MCP) endpoint starts whenever DayByDay runs. Use `./daybyday status` to check its HTTPS authentication challenge. The endpoint stays up while the vault is locked. Client requests require an unlocked vault and a valid Bearer key.

## First vault key

When you create a new vault, **Save your MCP key** shows a random key once. Store it in your client's private credential store. It has no automatic expiry and grants only `today:read`, which covers the date and summary counts. It cannot read item text, change records, unlock the vault or approve a proposal.

DayByDay supports **one active key**. The same key works after restarts and across both endpoints if you configure remote access. Replacing or revoking it invalidates the old key. Restarting, unlocking and upgrading never issue a new key. If you missed the dialog or use an existing vault, open **Settings → MCP access** to replace or generate a key. A revoked key stays revoked.

## Choose an endpoint

- **Local client.** Use `https://localhost:7443/api/mcp` and [trust the local CA](../operations/README.md#trust-https). No external account or connector is required.
- **Remote client.** A remote client resolves `localhost` on its own machine. If you choose to enable remote access, follow the [Cloudflare Tunnel guide](cloudflare-tunnel.md) and use the public HTTPS endpoint shown in **Settings → MCP access**. The endpoint is limited to `POST /api/mcp`. Cloudflare can see the key and MCP traffic. The web interface and key management remain local.

## Configure a client

1. Check that the client supports Streamable HTTP, a custom Bearer header and private credential storage. Keep TLS verification enabled. DayByDay has no MCP OAuth issuer.
2. Unlock the local app and open **Settings → MCP access**. If the initial key or another valid key already covers the required permissions, skip to step 4. For a manual key, select the permissions you need and choose **After 24 hours** (the manual form default), 30, 90 or 365 days, or **No automatic expiry**.
3. Choose **Generate key** or **Replace key**, review the selected permissions and re-enter the vault passphrase. The **Save your MCP key** dialog shows the key once. Save it directly in the client's private credential store before dismissing the dialog. If the response is lost, replace the key. Keep the secret out of URLs, command arguments, tool arguments, project files, logs and screenshots.
4. Configure the client using the connection properties below. Keep the browser session cookie, vault passphrase, recovery kit and provider credentials out of the MCP client.
5. Initialize the client, complete the handshake and call `tools/list`. With `today:read`, call `today_get` with empty arguments, then check `resources/list` and `resources/read` for `daybyday://planning/today`. Compare the date and counts with your sample records. Lock the vault and verify that access stops.

| Connection property | Value                                                                                                                                 |
| ------------------- | ------------------------------------------------------------------------------------------------------------------------------------- |
| Endpoint            | `https://localhost:7443/api/mcp` locally or the configured `https://mcp.example.com/api/mcp` on your own domain                       |
| Transport           | Stateless [Streamable HTTP](https://modelcontextprotocol.io/specification/latest/basic/transports) with one JSON-RPC message per POST |
| Authorization       | `Authorization: Bearer <key>` on each request, including discovery                                                                    |
| Content type        | `application/json`                                                                                                                    |
| Accept              | `application/json, text/event-stream`                                                                                                 |
| Origin              | If supplied, exactly the selected HTTPS origin, such as `https://localhost:7443` locally or `https://mcp.example.com` remotely        |

The [C# SDK](https://github.com/modelcontextprotocol/csharp-sdk) handles protocol negotiation. The [HTTP checks](../../tests/http_checks.py) use the 2025-11-25 handshake. Check the [verification record](../verification.md) before relying on compatibility with any specific client.

## Permission scopes

The [registry](../../dotnet/DayByDay.Api.Mcp/McpAccess.cs) maps 11 tools and one resource to five scopes. Discovery lists only the tools and resources available to the current key. The server checks the scope again on each call. Read and write scopes are independent. If a client must inspect records before editing them, select both scopes for that module. Read access can expose personal notes and history to the client and its configured services. Review the client's data handling before granting access.

| Scope              | Tool and arguments                                         | Effect                                                                                                                                     |
| ------------------ | ---------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------ |
| `today:read`       | `today_get()` and the resource `daybyday://planning/today` | Return the Vancouver date, counts of pending and overdue tasks and appointments, and a flag indicating whether the scan reached 200 items. |
| `planning:read`    | `items_list(offset = 0, limit = 50)`                       | Read tasks, events and notes, including their content. Use a nonnegative offset and a limit of 1 to 200.                                   |
| `planning:read`    | `item_history(id)`                                         | Read up to 100 earlier revisions of the item.                                                                                              |
| `planning:write`   | `item_create(item)`, `item_update(item)`                   | Create or update an item using its UUID and the applicable version. Completing a recurring task can create its next occurrence.            |
| `automation:read`  | `routines_list()`, `routine_preview(cron, zone)`           | Read routine definitions or preview the next five scheduled instants.                                                                      |
| `automation:read`  | `runs_list()`                                              | Read up to 100 recent runs, including status and available summaries.                                                                      |
| `automation:write` | `routine_create(routine)`, `routine_update(routine)`       | Create or change a schedule. An enabled routine can run automatically.                                                                     |
| `automation:write` | `run_request(routineId, id, simulate)`                     | Queue a simulation or a real run. The returned ID identifies the request. Check the run status separately.                                 |

The [MCP adapter](../../dotnet/DayByDay.Api.Mcp) calls the same Planning and Automation services as the REST controllers. Those services dispatch commands and queries through MediatR. The nested `item` and `routine` arguments follow the corresponding create or update request in the [REST contract](../backend/openapi.json). Inspect the client discovery schema for each tool before use.

## Review a change

A write scope allows the client to make changes without a separate confirmation field. Configure the client's approval policy before granting a write scope. Keep approval and rejection of routine proposals in the [local app](../business/README.md#try-the-three-routines). A real weekly review can create a note directly.

For a read-only scheduling check, grant `automation:read` and call `routine_preview` with these arguments.

```json
{
  "cron": "0 8 * * 1-5",
  "zone": "America/Vancouver"
}
```

For an intended write test in a disposable installation, use `planning:write` and call `item_create` with a new UUID. This synthetic example creates an undated task. Check **Inbox** in the web interface.

```json
{
  "item": {
    "id": "20f6b4d7-8cfb-4776-8e20-3a2012076d10",
    "title": "Review the sample schedule"
  }
}
```

For a new routine, use a fresh UUID, `version: 0`, `nextUtc: []` and `paused: true` while testing. The server calculates future occurrences. For a run, start with `simulate: true`. Keep the same request ID when retrying the same intent. A new ID can queue another run.

Updates replace the full item or routine. Send the current ID and version and preserve the fields you want to keep. After a conflict, refresh and reconcile the record. If a write response is lost, check the web interface or read the current state before retrying.

## Replace or revoke a key

Open **Settings → MCP access**, review the scopes and expiry, select **Replace key** or **Revoke key** and re-enter your passphrase. Replacing the key invalidates the old one on subsequent requests. Update every client that used it. Revoking the key disables access. A change to access cannot undo an operation that already committed or cancel an accepted run. Review pending runs in the web interface.

The web interface manages the grant through [DayByDay.Security.Business.McpGrant](../../dotnet/DayByDay.Security.Business.McpGrant). This endpoint requires the owner's unlocked session and the usual [same-origin and CSRF checks](../backend/README.md#how-a-task-is-created) for writes. The MCP key cannot administer it.

- `GET /api/mcp-access` returns `enabled`, `keyId`, `scopes`, `createdUtc`, `expiresUtc` and the configured `remoteEndpoint` when available. The `enabled` flag describes the key's validity. An expired key retains its ID. The response never includes a key or tunnel token.
- `POST /api/mcp-access` takes `passphrase`, `enabled`, `expectedKeyId`, `scopes` and `expiresInDays`. Use the current key ID or `null` for first issuance. On HTTP 409, refresh the profile and review the latest key before making another change.
- To issue or replace a key, use `enabled: true`, at least one distinct supported scope and an expiry of `1`, `30`, `90`, `365` or `0` for no expiry. To revoke, the web client sends `enabled: false`, `scopes: []` and `expiresInDays: 1`. The response is a JSON string containing the new key once, or `""` for revocation.

The [Security migrations](../../dotnet/DayByDay.Security.Common.Persistence/Migrations) replace the old single-purpose grant with `security.mcp_grants` and revoke any previous key. The database stores protected grant data with a digest of the key. Backups exclude grants. After [restoration or data key rotation](../operations/recovery.md), issue a new key only if a client still needs access.

## Troubleshooting and limits

- **Access denied.** For HTTP 401, check the vault, header, expiry and most recent key change. For HTTP 403, check the request origin and granted permissions. Refresh discovery after replacing a key. For a remote request, check the [tunnel route and headers](cloudflare-tunnel.md#create-the-named-tunnel-and-route). Keep TLS verification enabled.
- **Invalid requests.** The server rejects query strings, encoded request bodies, batches, duplicate JSON properties and unknown tool arguments. The body limit is 64 KiB with a maximum JSON depth of 12. The MCP rate limit is 60 requests per minute. Wait for the next window after HTTP 429.
- **Uncertain outcome.** An HTTP response alone cannot confirm a JSON-RPC operation succeeded. Check the tool result, then verify the current item, routine or run. Keep key material, private content and raw tool results out of diagnostics.
- **Audit scope.** The [middleware](../../dotnet/DayByDay.Api.Host/Middleware/LocalAccessMiddleware.cs) records the action and a correlation ID before dispatch and the HTTP status on return. Early denials and individual JSON-RPC errors may have no distinct audit outcome. An interrupted request can leave only a start event.
