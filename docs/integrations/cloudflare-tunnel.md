# Remote MCP through Cloudflare Tunnel

DayByDay runs locally. By default there is no connector and no public endpoint. Use this optional setup only if a compatible MCP client runs on another computer and you want it to reach the local vault. A client running on the same machine can use [local MCP](mcp.md#choose-an-endpoint) without a Cloudflare account.

**Only `POST /api/mcp` is available through the tunnel.** The web interface, sign-in, key management, REST API, OpenAPI, SignalR, database and backups stay local. The owner must unlock the vault locally. Locking it stops MCP access, including remote requests.

## Decide whether to enable remote access

You need your own Cloudflare account, a domain on Cloudflare, a dedicated hostname and a working [local installation](../operations/README.md). The client must support Streamable HTTP, Bearer authentication and secure credential storage. DayByDay does not provide an MCP OAuth issuer.

- A [named Cloudflare Tunnel](https://developers.cloudflare.com/tunnel/concepts/) keeps its identity and hostname across restarts. A [Quick Tunnel](https://developers.cloudflare.com/tunnel/get-started/quick-tunnels/) uses a temporary address. [Amazon CloudFront](https://docs.aws.amazon.com/AmazonCloudFront/latest/DeveloperGuide/Introduction.html) is a separate AWS content delivery service. This setup needs no AWS distribution.
- The public HTTPS connection [terminates at Cloudflare](https://developers.cloudflare.com/ssl/get-started/). **Cloudflare can see the MCP Bearer key, request contents and responses.** The remote client can also retain or forward personal information. Review both services' access, logging and retention policies. Keep the tunnel disabled if those parties must never see this data.
- The [connector](../../devops/local/docker/compose.tunnel.yml) opens an outbound connection to Cloudflare. Inside Docker it forwards requests over HTTP to the application's private MCP listener. You must trust Cloudflare, administrators of the Cloudflare account who can change routes, and the local Docker administrators. Keep port `8081` unpublished. No router port forwarding is needed.
- The [Cloudflare tunnel token](https://developers.cloudflare.com/tunnel/reference/tunnel-tokens/) lets a connector join that tunnel. The [DayByDay MCP key](mcp.md#replace-or-revoke-a-key) authorizes operations on the unlocked vault. Treat them as separate secrets. The connector never needs the vault passphrase, recovery kit or MCP key in its configuration.

## Create the named tunnel and route

1. Open **Networking → Tunnels** in the Cloudflare dashboard. [Create a tunnel](https://developers.cloudflare.com/tunnel/get-started/) dedicated to DayByDay and manage it remotely. Compose runs `cloudflared` for this installation. Skip installing a second connector on the host.
2. Under **Routes → Add route → Published application**, choose a dedicated hostname such as `mcp.example.com`. Replace that example everywhere with a hostname you control. Use the settings below, then save the route. Check the [DNS entry for the tunnel](https://developers.cloudflare.com/tunnel/concepts/routing/) and wait for a valid edge certificate.
3. Accept **HTTPS only** on this public hostname. One option is a [Cloudflare custom rule](https://developers.cloudflare.com/waf/custom-rules/create-dashboard/) with action **Block** for `(http.host eq "mcp.example.com" and not ssl)`. The [ssl field](https://developers.cloudflare.com/ruleset-engine/rules-language/fields/reference/ssl/) refers to the client's connection to Cloudflare. Always configure the MCP client with the HTTPS URL directly. A redirect cannot protect a key already sent over plain HTTP.
4. On the tunnel's **Overview** tab, locate **Tunnel token**. Use only its token value at the hidden DayByDay prompt. Do not copy a complete installation command, an account API token or a DayByDay key into that prompt.

| Setting          | Value for the example                                                                                                                                      |
| ---------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Public hostname  | `mcp.example.com`                                                                                                                                          |
| Service URL      | `http://app:8081` using the Compose service name                                                                                                           |
| Path filter      | Optional `^/api/mcp$` if the dashboard offers path matching. Preserve the original request path.                                                           |
| HTTP Host Header | Leave the [override](https://developers.cloudflare.com/tunnel/reference/origin-parameters/#httphostheader) empty so the request retains `mcp.example.com`. |
| Client endpoint  | `https://mcp.example.com/api/mcp`                                                                                                                          |

Publish only this route. Avoid wildcard hostnames, path rewrites, alternate origins and routes to the local app. Keep the [Cloudflare request headers](https://developers.cloudflare.com/fundamentals/reference/http-headers/) intact. The [private listener](../../dotnet/DayByDay.Api.Host/Configuration/McpIngress.cs) requires the configured hostname, `X-Forwarded-Proto: https` and a valid `CF-Connecting-IP`. Omit `Origin` or use the exact public origin, such as `https://mcp.example.com`. Requests with cookies, cross-site fetches and paths with query strings are rejected. Clients send the Bearer header, leaving the forwarding headers to Cloudflare.

## Connect the installation

From the repository root, use a private terminal without session recording. Complete or pause ongoing work first. Stopping the installation interrupts the app, scheduler and backup service.

```sh
./daybyday down
./daybyday tunnel configure --hostname mcp.example.com
./daybyday up
./daybyday tunnel status
./daybyday tunnel check
```

Paste only the tunnel token at the hidden prompt. The hostname argument is a public DNS name without a scheme, port, wildcard or path. The [CLI](../../devops/local/docker/cli.py) stores `tunnel-hostname` and `tunnel-token` with mode `0600` in the private configuration folder (`DAY_HOME`). Only the connector receives a read-only mount of the [token file](https://developers.cloudflare.com/tunnel/reference/run-parameters/#token-file). Keep it out of the repository, shell history, screenshots and diagnostic output.

The installer checks local HTTPS before starting the connector. `./daybyday tunnel status` reports the configured endpoint and the connector's Compose status. The health check uses the connector's internal readiness endpoint. It cannot establish that DNS, edge TLS, the dashboard route or a client credential works. The endpoint in **Settings → MCP access** also reflects configuration.

Run `./daybyday tunnel check` to send one HTTPS request to the configured public hostname. It sends no secrets and follows no redirects. The expected HTTP 401 response includes the DayByDay Bearer challenge. This tests the route without unlocking the vault. It does not verify a particular key or grant.

## Connect a client

1. Open [the local app](https://localhost:7443), unlock the vault and review **Settings → MCP access**. An existing valid MCP key works for both endpoints. If no active key exists, [generate a key](mcp.md#configure-a-client) with only the permissions required. Start with **Today’s counts** and a short expiry for a synthetic check.
2. Configure the remote client with the exact HTTPS endpoint from `tunnel status`, the [MCP transport settings](mcp.md#configure-a-client) and the MCP key in its secret store. Keep TLS verification enabled and cookies off. The tunnel token stays on the installation.
3. If you have chosen to activate remote access, use synthetic records and start with discovery and `today_get`. Lock the vault in the local app and confirm that subsequent calls fail. Do not use real writes to check connectivity. Review [scope effects](mcp.md#permission-scopes) before enabling a write scope.

A normal `./daybyday down` stops the connector and retains its configuration. The next `./daybyday up` reconnects using the same hostname and token. Unlock the vault locally after startup. A valid MCP key does not need rotation just because the tunnel or computer restarted. The endpoint is unavailable while the machine is asleep, offline or stopped.

## Disable, replace or recover access

Run the following command to stop and remove the connector immediately and delete the two local tunnel configuration files.

```sh
./daybyday tunnel disable
```

The running app can still show the configured endpoint until it restarts. To remove the private listener and network, restart without the connector.

```sh
./daybyday down
./daybyday up
./daybyday tunnel status
```

- **Keep local MCP only.** Disabling the tunnel leaves the local MCP key unchanged. Remove the public route and associated DNS record in Cloudflare if no longer needed. The CLI cannot remove remote configuration or revoke a Cloudflare token.
- **Replace the hostname or tunnel token.** Adjust the Cloudflare configuration and repeat the [connection sequence](#connect-the-installation). Update clients if the hostname changes.
- **Suspected exposure.** Lock the vault locally. Disable the connector, [rotate the Cloudflare token and disconnect existing replicas](https://developers.cloudflare.com/tunnel/reference/tunnel-tokens/), and [revoke or replace the MCP key](mcp.md#replace-or-revoke-a-key) before reconnecting. Review accepted runs and committed changes. Rotating a tunnel token alone can leave existing replicas connected.
- **Connection failure.** The local app can remain available if connector startup fails. Check the machine's connectivity, connector health, DNS, edge certificate, exact hostname, route and forwarding headers. For an authorization error, check the unlocked vault, active key, selected scopes and client header. Never expose the web interface, turn off TLS verification or publish a Docker port to troubleshoot.

The [verification record](../verification.md) distinguishes local checks from public activation. No public tunnel or live client is required for the repository tests.
