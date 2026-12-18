# Cloudflare Tunnel for MCP

Use the bare hostname as the external MCP address. Replace `mcp.example.com` in this guide with the hostname on your tunnel.

| Where               | Address                                               | Request                                                |
| ------------------- | ----------------------------------------------------- | ------------------------------------------------------ |
| External MCP client | `https://mcp.example.com`                             | `POST /`                                               |
| Local MCP client    | `https://localhost:7443/api/mcp`                      | `POST /api/mcp`                                        |
| Docker origin       | `http://app:8081` or the configured `http://app:8082` | Accepts both paths for authenticated MCP POST requests |

The browser interface, settings, Google callback, OpenAPI and activity REST API stay local. A browser visiting the public hostname should see a rejection. Never route Cloudflare to port 7443 or 8443. Keep the connector and the server in the same Compose project.

## Deliver the root to MCP

A Cloudflare [tunnel path filter](https://developers.cloudflare.com/tunnel/features/locally-managed-tunnels/configuration-file/) matches the incoming path. It preserves that path when forwarding to the origin. If the filter matches only `/api/mcp`, the root never reaches Docker without a separate rewrite. Choose one configuration.

- **Dedicated hostname.** Clear **Path** in the published application route or set it to `^/$` to match only the root. Keep the original hostname and the service URL from `./daybyday tunnel status`. The [DayByDay listener](../../dotnet/DayByDay.Api.Host/Configuration/McpIngress.cs) maps an exact root POST to the MCP handler internally. A blank filter also allows existing clients to reach `/api/mcp`. Other paths, browser navigation and query strings are rejected.
- **Existing `/api/mcp` filter.** Keep the filter and create a [URL Rewrite Rule](https://developers.cloudflare.com/rules/transform/url-rewrite/create-dashboard/) under **Rules → Overview → Create rule** for the domain. Use the following custom filter, substituting your hostname.

```text
(http.host eq "mcp.example.com" and http.request.method eq "POST" and http.request.uri.path eq "/")
```

For the rewrite option set **Path → Rewrite to → Static** to `/api/mcp`, preserve the query string and deploy. The external client keeps its original URL. No redirect or key rotation is needed. To undo the rewrite, disable that rule and restore the previous route and client settings.

## Configure a named tunnel

1. In the [Cloudflare dashboard](https://dash.cloudflare.com/), open **Networking → Tunnels** and select the existing tunnel or create a remotely managed tunnel with a unique name. Use a domain in your Cloudflare account. See the [Cloudflare instructions](https://developers.cloudflare.com/cloudflare-one/networks/connectors/cloudflare-tunnel/get-started/create-remote-tunnel/).
2. In the tunnel's published application routes, use a dedicated hostname such as `mcp.example.com`. Set service type **HTTP** and URL **app:8081**. If you enter a full service URL, use `http://app:8081`. Keep the original Host header. Follow the [root routing steps](#deliver-the-root-to-mcp). Remove any old route to the web interface for this hostname. Require HTTPS at the edge and avoid interactive browser challenges on the MCP route.
3. If a working Docker connector already exists for this installation, keep it. Otherwise select Docker in the dashboard and copy only the connector token from the command. Do not run the dashboard's installation command. On a new machine use `./setup.sh --cloudflare`. On an installed machine use the commands below. Enter the token at the hidden terminal prompt.

```sh
./daybyday down
./daybyday tunnel configure --hostname mcp.example.com
./daybyday up
```

The installer neither installs a system service nor edits Cloudflare routes or DNS. The [Docker connector](../../devops/local/docker/compose.tunnel.yml) reads its own token file. The token lets a connector join the tunnel. An MCP client needs a separate Bearer key.

## Match a route that already uses port 8082

A previous installation may already have a published Docker route to `http://app:8082`. Keep the existing hostname and select the matching private origin. This avoids a 502 without adding a second connector. Both choices serve only MCP. Only one origin is bound, and neither port is published on the host.

```sh
./daybyday tunnel origin --port 8082
./setup.sh
./daybyday tunnel check
```

For a new route use the default `http://app:8081`. To switch back, use `./daybyday tunnel origin --port 8081`, run `./setup.sh`, and make the matching change in Cloudflare. Check `./daybyday tunnel status` for the saved value.

## Give a client access

1. Open [local Settings](https://localhost:7443/) and find MCP. Review the displayed endpoint. Select only the permissions needed and issue a key. Save it in the client's private credential store. Avoid putting secrets in URLs, shell history or logs.
2. Use Streamable HTTP at `https://mcp.example.com` with `Authorization: Bearer <key>`. See [MCP permissions and activity](mcp.md). The connector can be healthy with no key issued. All tool calls then fail authentication.
3. Verify the connector and challenge without sending any credentials.

```sh
./daybyday tunnel status
./daybyday tunnel check
```

The check expects HTTP 401 with a DayByDay Bearer challenge. Confirm the client can discover only the permitted tools. Rotate the key in Settings to replace it, or revoke it to disable access. This also affects local MCP clients using that key. The tunnel itself remains connected until disabled separately.

## Check DNS separately

When the host's resolver cannot find the public hostname, clients on the same computer can use `https://localhost:7443/api/mcp`. For a separate test from a network where public DNS is appropriate, replace the sample hostname and run this with a curl build that supports DNS over HTTPS. It uses Cloudflare DNS only for this call. It sends no key or cookies.

```sh
curl --doh-url https://cloudflare-dns.com/dns-query \
  --silent --show-error --max-time 15 --output /dev/null --dump-header - \
  -H 'Content-Type: application/json' --data '{}' https://mcp.example.com
```

Expect HTTP 401 with `WWW-Authenticate: Bearer realm="DayByDay"`. If this succeeds while ordinary lookup fails, compare the DNS resolver, cache and filtering policy on the client network. Keep the configured hostname for HTTPS. Never hard-code edge IPs. Do not send a key to a diagnostic service.

## Troubleshooting

- **502 or intermittent failures.** Check the [Cloudflare origin diagnostics](https://developers.cloudflare.com/cloudflare-one/networks/connectors/cloudflare-tunnel/troubleshoot-tunnels/common-errors/). Ensure the app is running, the route matches the private port in `./daybyday tunnel status` and only the intended Docker connector is active. Within that container, `localhost` points to the connector itself. A second connector on Linux cannot resolve Docker's `app` service name. On a dedicated host, inspect `systemctl is-active cloudflared` and `systemctl is-enabled cloudflared`. Only if that service is an unwanted duplicate for this tunnel and serves nothing else, use `sudo systemctl disable --now cloudflared`.
- **404 on a root POST.** If a POST to `/api/mcp` returns a DayByDay 401 challenge, check the [path filter or rewrite](#deliver-the-root-to-mcp). The connector may be healthy even when a root request misses the route. The check always tests the public root.
- **403 or 404 on a GET.** Expected. On a POST check the exact root path without a query, HTTPS, hostname and forwarded headers. Remove browser cookies and cross-origin headers. Use an MCP client. An interactive Access redirect prevents the credential-free route check.
- **401 on a client.** Check whether a key is active or has been rotated. The Cloudflare token cannot call tools. If a tool is missing, review its scopes.
- **No remote endpoint.** Check `./daybyday tunnel status`. The hostname is supplied to the app at startup. Use `./daybyday down` then `./daybyday up` after changing it.

To retire the connector, revoke the MCP key in local Settings, run `./daybyday tunnel disable` then `./daybyday down` and `./daybyday up`. Remove the published route in Cloudflare. Rotate a compromised tunnel token in the dashboard. The provider terminates remote HTTPS and can see MCP traffic. Treat the provider account and token as sensitive.
