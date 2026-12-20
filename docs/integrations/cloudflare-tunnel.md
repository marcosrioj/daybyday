# Cloudflare Tunnel for MCP

Use a dedicated hostname with **Path left empty** in Cloudflare. In the external MCP client, enter the HTTPS hostname from **Settings → MCP access** without a path. Replace `mcp.example.com` below with your own hostname.

| Where               | Address                                               | Request                                            |
| ------------------- | ----------------------------------------------------- | -------------------------------------------------- |
| External MCP client | `https://mcp.example.com`                             | `POST /`                                           |
| Local MCP client    | `https://localhost:7443/api/mcp`                      | `POST /api/mcp`                                    |
| Gmail Pub/Sub push  | `https://mcp.example.com/api/mail/push`               | `POST /api/mail/push` with a Google-signed token   |
| Docker origin       | `http://app:8081` or the configured `http://app:8082` | Accepts the MCP paths and the exact push path only |

The same route carries [Gmail notifications](gmail.md#receive-new-email) when they are configured. The browser interface, settings, Google and ChatGPT callbacks, OpenAPI and all other REST endpoints stay local. A browser visiting the public hostname should see a rejection. Never route Cloudflare to port 7443 or 8443. Keep the connector and the server in the same Compose project.

## Deliver the root to MCP

1. Run `./daybyday tunnel status` from the project root to find the saved hostname and Docker origin for an existing installation.
2. In the [Cloudflare dashboard](https://dash.cloudflare.com/), open **Networking → Tunnels**, select your tunnel and edit the published application route for that hostname.
3. Clear **Path** completely. Keep **HTTP** and the Docker service shown by the command, such as `app:8082`. Keep the original Host header. Save the route.
4. Run `./daybyday tunnel check`. Expect HTTP 401 with the DayByDay Bearer challenge. If local name resolution fails, [check DNS separately](#check-dns-separately).
5. In each remote client, replace `https://mcp.example.com/api/mcp` with `https://mcp.example.com`. Keep the existing key and scopes. Local clients keep `https://localhost:7443/api/mcp`.

A [tunnel path filter](https://developers.cloudflare.com/tunnel/features/locally-managed-tunnels/configuration-file/) restricted to `/api/mcp` would exclude `POST /`. The [private Docker listener](../../dotnet/DayByDay.Api.Host/Configuration/McpIngress.cs) handles the root directly and still accepts `POST /api/mcp` for older clients. The same listener accepts the exact Gmail push path. It rejects browser navigation, query strings and all other paths. No URL rewrite, redirect, Docker restart or key rotation is required when only the route filter changes.

To undo the change, restore the previous path filter and the matching URL in each remote client. A client configured for the root will then miss that route.

## Configure a named tunnel

1. In the [Cloudflare dashboard](https://dash.cloudflare.com/), open **Networking → Tunnels** and select the existing tunnel or create a remotely managed tunnel with a unique name. Use a domain in your Cloudflare account. See the [Cloudflare instructions](https://developers.cloudflare.com/cloudflare-one/networks/connectors/cloudflare-tunnel/get-started/create-remote-tunnel/).
2. Publish a dedicated hostname such as `mcp.example.com`. Leave **Path** empty, select **HTTP** and set the service URL to **app:8081**. Keep the original Host header. For an existing installation, [keep the configured origin](#deliver-the-root-to-mcp). Remove any old route to the web interface for this hostname. Require HTTPS at the edge and avoid interactive browser challenges on the MCP route.
3. If a working Docker connector already exists for this installation, keep it. Otherwise select Docker in the dashboard and copy only the connector token from the command. Do not run the dashboard's installation command. On a new machine use `./setup.sh --cloudflare`. On an installed machine use the commands below. Enter the token at the hidden terminal prompt.

```sh
./daybyday down
./daybyday tunnel configure --hostname mcp.example.com
./daybyday up
```

The installer neither installs a system service nor edits Cloudflare routes or DNS. The [Docker connector](../../devops/local/docker/compose.tunnel.yml) reads its own token file. The token lets a connector join the tunnel. An MCP client needs a separate Bearer key.

## Match a route that already uses port 8082

Check `./daybyday tunnel status` first. If it already shows the same origin as Cloudflare, skip this step. Either port accepts MCP and the exact `POST /api/mail/push` route for [Gmail notifications](gmail.md#notification-handling). Only one origin is bound, and neither port is published on the host.

If Cloudflare points to `http://app:8082` and DayByDay still uses port 8081, switch the private listener during a [normal update](../operations/README.md#daily-operation).

```sh
./daybyday tunnel origin --port 8082
./setup.sh
./daybyday tunnel check
```

For a new route use the default `http://app:8081`. To switch back, use `./daybyday tunnel origin --port 8081`, run `./setup.sh`, and make the matching change in Cloudflare. Check `./daybyday tunnel status` for the saved value.

## Give a client access

1. Open [local Settings](https://localhost:7443/) and select **MCP access**. Copy the remote endpoint. For a new client, grant only the permissions needed and save the key in the client's private credential store. Avoid putting secrets in URLs, shell history or logs.
2. Use Streamable HTTP at `https://mcp.example.com` with `Authorization: Bearer <key>`. See [MCP permissions and activity](mcp.md). The connector can be healthy with no key issued. All tool calls then fail authentication.
3. Verify the connector and challenge without sending any credentials.

```sh
./daybyday tunnel status
./daybyday tunnel check
```

The check sends an anonymous `POST /` with an empty JSON object. It succeeds only if the origin returns HTTP 401 with `WWW-Authenticate: Bearer realm="DayByDay"`. This confirms that the root reaches the Bearer challenge. It does not test an active key. To check permissions, connect with your authorized client and run `tools/list`. Confirm it sees only the permitted tools. Opening the hostname in a browser sends a GET and should fail.

Rotate the key in Settings to replace it, or revoke it to disable access. This affects every client using that key. The tunnel remains connected until disabled separately.

## Check DNS separately

The standard check uses the computer's resolver. If it reports a local DNS error, use this optional command from the project root on a network that permits public DNS and direct HTTPS connections.

```sh
./daybyday tunnel check --public-dns
```

This requires [curl 7.84 or newer](https://curl.se/docs/manpage.html#-w) with [DNS over HTTPS](https://curl.se/docs/manpage.html#--doh-url). It queries Cloudflare DNS for the configured hostname, then sends the same anonymous root POST over verified HTTPS. It ignores curl configuration and proxies for this check, follows no redirects and leaves system and client DNS settings unchanged. The computer must still be able to resolve `cloudflare-dns.com`.

If only the public check succeeds, review DNS caching and filtering on the client network. Keep the hostname for TLS. Avoid fixed edge IP addresses. A client on the same machine can also use `https://localhost:7443/api/mcp`.

## Troubleshooting

- **502 or intermittent failures.** Check the [Cloudflare origin diagnostics](https://developers.cloudflare.com/cloudflare-one/networks/connectors/cloudflare-tunnel/troubleshoot-tunnels/common-errors/). Ensure the app is running, the route matches the private port in `./daybyday tunnel status` and only the intended Docker connector is active. Within that container, `localhost` points to the connector itself. A second connector on Linux cannot resolve Docker's `app` service name. On a dedicated host, inspect `systemctl is-active cloudflared` and `systemctl is-enabled cloudflared`. Only if that service is an unwanted duplicate for this tunnel and serves nothing else, use `sudo systemctl disable --now cloudflared`.
- **404 on a root POST.** Verify the dedicated hostname and [clear the Path field](#deliver-the-root-to-mcp). A healthy connector can still have a filter that excludes the root.
- **Gmail notifications fail with 401 or 403.** Check that the push subscription uses the endpoint from **Settings → Mail** exactly, authentication with the saved service account and an empty audience. Pub/Sub retries rejected deliveries.
- **403 or 404 on a GET.** Expected. On a POST check the exact root path without a query, HTTPS, hostname and forwarded headers. Remove browser cookies and cross-origin headers. Use an MCP client. An interactive Access redirect prevents the credential-free route check.
- **401 on a client.** Check whether a key is active or has been rotated. The Cloudflare token cannot call tools. If a tool is missing, review its scopes.
- **No remote endpoint.** Check `./daybyday tunnel status`. The hostname is supplied to the app at startup. Use `./daybyday down` then `./daybyday up` after changing it.

To retire the connector, revoke the MCP key in local Settings, run `./daybyday tunnel disable` then `./daybyday down` and `./daybyday up`. Remove the published route in Cloudflare. Rotate a compromised tunnel token in the dashboard. The provider terminates remote HTTPS and can see MCP and Gmail push traffic. Disabling the tunnel also interrupts new Gmail notifications. Treat the provider account and token as sensitive.
