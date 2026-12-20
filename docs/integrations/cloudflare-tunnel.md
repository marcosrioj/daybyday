# Cloudflare Tunnel for MCP, Gmail and optional browser access

Use a dedicated hostname with **Path left empty** in Cloudflare. In the external MCP client, enter the HTTPS hostname from **Settings → MCP access** without a path. Replace `mcp.example.com` below with your own hostname.

| Where               | Address                                               | Request                                          |
| ------------------- | ----------------------------------------------------- | ------------------------------------------------ |
| External MCP client | `https://mcp.example.com`                             | `POST /`                                         |
| Local MCP client    | `https://localhost:7443/api/mcp`                      | `POST /api/mcp`                                  |
| Gmail Pub/Sub push  | `https://mcp.example.com/api/mail/push`               | `POST /api/mail/push` with a Google-signed token |
| Optional browser    | `https://daybayday.marcoslima.ca/`                    | `GET /`, Google sign-in and owner API calls      |
| Docker origin       | `http://app:8081` or the configured `http://app:8082` | One private listener on the Docker network       |

The MCP hostname also carries [Gmail notifications](gmail.md#receive-new-email). Enabling browser access preserves both machine routes. Keep the connector and server in the same Compose project. Never publish the Docker origin ports, database, development server, loopback HTTPS or ChatGPT callback. Cloudflare terminates HTTPS and can see browser data, session cookies, OAuth exchanges, MCP keys and Gmail notifications. Enable only the routes you need and protect the Cloudflare account and tunnel token.

## Enable browser access

With an existing Docker connector, `./setup.sh` enables `daybayday.marcoslima.ca` by default. `./setup.sh --cloudflare` does the same when adding a connector. Setup keeps any saved browser hostname or explicit opt-out, including during recreation. Use `--no-web` to keep browser access local. Without a connector the app stays local.

Setup configures the app only. Check the Cloudflare route, DNS and Google redirect before relying on remote sign-in. Run commands on the installed computer in the checkout root with the original `DAY_HOME`. For a custom hostname, substitute it throughout.

1. Run `./daybyday tunnel status` and compare its saved hostname and origin with the published route in **Cloudflare → Networking → Tunnels**. Check the existing MCP route with `./daybyday tunnel check`. If there is no connector, [configure one](#configure-a-named-tunnel) first. Keep the current private port, MCP hostname, push audience and token.
2. In **Google Cloud → Google Auth Platform → Clients**, edit the [existing Web application client](google-calendar.md#create-a-web-client). Keep `https://localhost:7443/api/session/google/callback` and add `https://daybayday.marcoslima.ca/api/session/google/callback` under **Authorized redirect URIs**. Save both on the same client with no trailing slash. For remote schedule consent, register both callbacks on its [separate schedule client](google-calendar.md#check-task-schedules) too. Complete [ChatGPT sign-in](chatgpt.md#connect-chatgpt-to-the-app) on the installed computer.
3. Under **Caching → Cache Rules**, create a [cache bypass](https://developers.cloudflare.com/cache/how-to/cache-rules/create-dashboard/) for the entire browser hostname. Match `(http.host eq "daybayday.marcoslima.ca")`, choose **Cache eligibility → Bypass cache**, and ensure no other rule overrides it or browser cache headers. Disable logging of query strings, headers and bodies that could contain codes, cookies or keys. Require HTTPS at the edge and [redirect the HTTP entry page](#use-standard-browser-ports). Keep machine routes free of browser challenges, Access redirects, cookie requirements and rewrites.
4. In the same tunnel, [publish an application](https://developers.cloudflare.com/tunnel/concepts/routing/) for the browser hostname if it differs from the MCP hostname. Leave **Path** empty, select **HTTP**, use the exact private service from step 1, such as `app:8082`, and leave **HTTP Host Header** unset. Check that the DNS entry targets this tunnel. Leave the existing machine route untouched. If the hostnames already match, use the existing empty-Path route without adding another one.
5. Check the browser hostname in `./daybyday tunnel status`. If the app already serves the intended hostname, proceed to step 6. For an existing connector on a previous release with no saved browser choice, a [normal update](../operations/README.md#daily-operation) enables the default. The restart ends existing sessions.

   ```sh
   ./daybyday backup
   ./setup.sh
   ./daybyday doctor
   ./daybyday tunnel status
   ./daybyday tunnel check
   ```

   To change the hostname or re-enable access after opting out, run `./daybyday tunnel web --hostname daybayday.marcoslima.ca` before the update. On the current release, apply that command with `./daybyday down` followed by `./daybyday up`. The launcher reads the private `tunnel-web-hostname` setting and supplies `DAY_WEB_HOSTNAME` through the tunnel overlay. If an older installation has no saved browser hostname, `./daybyday up` alone keeps browser access local.

6. On another network, open `https://daybayday.marcoslima.ca/` in a private browser. Check for the setup form only on a new installation or **Sign in with Google** on a configured one. A signed-out visit to `https://daybayday.marcoslima.ca/api/questions` should return a JSON 401. Sign in as the owner, check the public callback returns to this hostname, then sign out. Confirm local sign-in still works separately. Verify machine access with [tool discovery](#give-a-client-access) and check Pub/Sub delivery independently. Connector health and a local probe alone cannot prove external browser access.

The [ingress](../../dotnet/DayByDay.Api.Host/Configuration/McpIngress.cs) checks the private port, original hostname, [Cloudflare headers](https://developers.cloudflare.com/fundamentals/reference/http-headers/) and the Docker peer for browser traffic. On distinct hostnames the machine host rejects the dashboard and the browser host rejects MCP and push. On a shared hostname `GET /` opens the browser entry and exact `POST /` still reaches MCP. Both MCP paths and the Gmail push target keep their own credentials. Scoped REST scripts stay on localhost.

## Use standard browser ports

Use `https://daybayday.marcoslima.ca/` on the internet. HTTPS defaults to port 443. Port 80 serves ordinary HTTP. Keep [both public ports at Cloudflare](https://developers.cloudflare.com/fundamentals/reference/network-ports/). The existing named tunnel still forwards to the private Docker service, such as `http://app:8082`. No router forwarding, public Docker port, certificate installation on another computer or port number in the browser address is needed.

For visitors who type `http://daybayday.marcoslima.ca/`, use a [Single Redirect](https://developers.cloudflare.com/rules/url-forwarding/single-redirects/create-dashboard/) in the Cloudflare zone. Under **Rules → Create rule → Redirect Rule**, select **Custom filter expression** and enter this expression.

```text
(http.host eq "daybayday.marcoslima.ca" and not ssl and http.request.uri.path eq "/" and http.request.method in {"GET" "HEAD"})
```

Set a **Static** target of `https://daybayday.marcoslima.ca/`, status **301**, and leave **Preserve query string** off. Deploy the rule. It matches the browser entry alone and leaves machine POSTs and OAuth exchanges alone. Use only HTTPS for Google redirects, scripts and machine clients. The host rejects requests forwarded with an insecure scheme.

From outside the host network, check the response without cookies. Expect a redirect to the exact HTTPS address on the first request, then a 200 entry page and a 401 on the private endpoint.

```sh
curl --disable --silent --show-error --head http://daybayday.marcoslima.ca/
curl --disable --silent --show-error --output /dev/null --write-out '%{http_code}\n' https://daybayday.marcoslima.ca/
curl --disable --silent --show-error --output /dev/null --write-out '%{http_code}\n' https://daybayday.marcoslima.ca/api/questions
```

## Disable browser access only

Remove the browser-only HTTP redirect if you created one. For a distinct hostname, remove only its browser application route and corresponding DNS record in Cloudflare to stop public browser traffic immediately. For a shared hostname, keep the existing route and DNS record. Save the local change and restart the app during a maintenance window.

```sh
./daybyday tunnel web --disable
./daybyday down
./daybyday up
./daybyday doctor
./daybyday tunnel check
```

The `web --disable` command saves the same opt-out as `./setup.sh --no-web`. It persists through updates and recreation. To change it, [set a browser hostname](#enable-browser-access) explicitly. The restart briefly interrupts requests and revokes browser sessions. The existing connector, MCP key, push subscription and Google grants remain configured. Check that remote browser access is gone, local sign-in works and MCP still returns its 401 Bearer challenge. Remove the public Google redirect URI if retiring browser access permanently. Keep the local URI. The separate `./daybyday tunnel disable` command removes the connector token and the saved browser choice. It interrupts machine traffic too.

## Deliver the root to MCP

1. Run `./daybyday tunnel status` from the project root to find the saved hostname and Docker origin for an existing installation.
2. In the [Cloudflare dashboard](https://dash.cloudflare.com/), open **Networking → Tunnels**, select your tunnel and edit the published application route for that hostname.
3. Clear **Path** completely. Keep **HTTP** and the Docker service shown by the command, such as `app:8082`. Keep the original Host header. Save the route.
4. Run `./daybyday tunnel check`. Expect HTTP 401 with the DayByDay Bearer challenge. If local name resolution fails, [check DNS separately](#check-dns-separately).
5. In each remote client, replace `https://mcp.example.com/api/mcp` with `https://mcp.example.com`. Keep the existing key and scopes. Local clients keep `https://localhost:7443/api/mcp`.

A [tunnel path filter](https://developers.cloudflare.com/tunnel/features/locally-managed-tunnels/configuration-file/) restricted to `/api/mcp` would exclude `POST /`. The [private Docker listener](../../dotnet/DayByDay.Api.Host/Configuration/McpIngress.cs) handles the root directly and still accepts `POST /api/mcp` for older clients. The same listener accepts the exact Gmail push path. Machine targets reject query strings. No URL rewrite, redirect, Docker restart or key rotation is required when only the route filter changes.

To undo the change, restore the previous path filter and the matching URL in each remote client. A client configured for the root will then miss that route.

## Configure a named tunnel

1. In the [Cloudflare dashboard](https://dash.cloudflare.com/), open **Networking → Tunnels** and select the existing tunnel or create a remotely managed tunnel with a unique name. Use a domain in your Cloudflare account. See the [Cloudflare instructions](https://developers.cloudflare.com/cloudflare-one/networks/connectors/cloudflare-tunnel/get-started/create-remote-tunnel/).
2. Publish a dedicated hostname such as `mcp.example.com`. Leave **Path** empty, select **HTTP** and set the service URL to **app:8081**. Keep the original Host header. For an existing installation, [keep the configured origin](#deliver-the-root-to-mcp). Keep one route per hostname, even when the browser and machine hostnames match. Require HTTPS at the edge and avoid interactive browser challenges on the MCP route.
3. If a working Docker connector already exists for this installation, keep it. Otherwise select Docker in the dashboard and copy only the connector token from the command. Do not run the dashboard's installation command. Run `./setup.sh --cloudflare` to add the connector with the [browser default](#enable-browser-access) or `./setup.sh --cloudflare --no-web` to use the connector for machine traffic only. To add the connector manually to an existing installation, use the commands below. Manual configuration preserves the current browser choice and never selects a default. Enter the token at the hidden terminal prompt.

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

The check sends an anonymous `POST /` with an empty JSON object. It succeeds only if the origin returns HTTP 401 with `WWW-Authenticate: Bearer realm="DayByDay"`. This confirms that the root reaches the Bearer challenge. It does not test an active key. To check permissions, connect with your authorized client and run `tools/list`. Confirm it sees only the permitted tools. A browser GET should fail unless the hostname is also enabled for the browser.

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
- **403 or 404 on a GET.** Expected for a machine-only hostname. For browser access check the saved hostname, last restart, Docker connector, original Host header and HTTPS at the edge. For MCP, use the exact root POST without a query or cookies. An interactive Access redirect prevents the credential-free route check.
- **401 on a client.** Check whether a key is active or has been rotated. The Cloudflare token cannot call tools. If a tool is missing, review its scopes.
- **No remote endpoint.** Check `./daybyday tunnel status`. The hostname is supplied to the app at startup. Use `./daybyday down` then `./daybyday up` after changing it.

To retire the connector, revoke the MCP key in local Settings, run `./daybyday tunnel disable` then `./daybyday down` and `./daybyday up`. Remove the published route in Cloudflare. Rotate a compromised tunnel token in the dashboard. The provider terminates remote HTTPS and can see MCP and Gmail push traffic. Disabling the tunnel also interrupts new Gmail notifications. Treat the provider account and token as sensitive.
