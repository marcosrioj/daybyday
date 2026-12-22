# Cloudflare Tunnel for MCP, Gmail and optional browser access

Use one route per hostname with **Path left empty** in Cloudflare. Browsers and MCP clients can share the same hostname. In the external MCP client, enter the address from **Settings → MCP access**: the HTTPS hostname and your user ID. Each user has their own. Replace `mcp.example.com` below with your own hostname.

| Where               | Address                                                                                                         | Request                                                          |
| ------------------- | --------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------- |
| External MCP client | `https://mcp.example.com/<user ID>`                                                                             | `POST /<user ID>`                                                |
| Owner's older route | `https://mcp.example.com`                                                                                       | `POST /` and `POST /api/mcp`, owner only                         |
| Local MCP client    | `https://localhost:7443/api/mcp`                                                                                | `POST /api/mcp`, or `POST /<user ID>` for any user               |
| Gmail Pub/Sub push  | `https://mcp.example.com/api/mail/push`                                                                         | `POST /api/mail/push` with a Google-signed token                 |
| Calendar changes    | `https://mcp.example.com/api/planning/sync/notify`                                                              | `POST /api/planning/sync/notify` with a channel token (optional) |
| OAuth for MCP       | `https://mcp.example.com/.well-known/oauth-authorization-server` and `/api/oauth/register`, `/token`, `/revoke` | Public, no cookie or key. See [OAuth routes](#oauth-routes)      |
| Optional browser    | `https://daybyday.marcoslima.ca/`                                                                               | `GET /`, Google sign-in and owner API calls                      |
| Docker origin       | `http://app:8081` or the configured `http://app:8082`                                                           | One private listener on the Docker network                       |

The MCP hostname also carries [Gmail notifications](gmail.md#receive-new-email). Enabling browser access preserves both machine routes. Keep the connector and server in the same Compose project. Never publish the Docker origin ports, database, development server, loopback HTTPS or ChatGPT callback. Cloudflare terminates HTTPS and can see browser data, session cookies, OAuth exchanges, MCP keys and Gmail notifications. Enable only the routes you need and protect the Cloudflare account and tunnel token.

## Calendar change notifications

Two-way [Google sync](google-calendar.md#two-way-sync) polls Google every 15 minutes. To read Calendar changes sooner, save the `DAY_SYNC_WEBHOOK` variable in [Admin → Variables](../operations/admin.md#variables) as `https://mcp.example.com/api/planning/sync/notify`. The address must be HTTPS and end exactly with that path. The route is reachable only through the connector, answers 401 to anything without the channel ID and secret that DayByDay gave Google, and changes nothing except a flag that brings the next sync forward. A browser hostname does not carry it. Google Tasks has no notifications, so tasks always wait for the poll. Verify this route with a disposable Google account: no test here reached Google.

## OAuth routes

An assistant that signs in with [OAuth](oauth.md) uses the MCP hostname for `GET /.well-known/oauth-protected-resource`, `GET /.well-known/oauth-protected-resource/<user ID>`, `GET /.well-known/oauth-authorization-server`, `POST /api/oauth/register`, `POST /api/oauth/token` and `POST /api/oauth/revoke`. With **Path** empty in Cloudflare they need no new route. The host accepts these exact paths on the connector (the per-user metadata path only with a canonical user ID), refuses a cookie or a key on them and limits them by caller address (60 a minute), by client (30) and together (120). The address is the one in `CF-Connecting-IP`, trusted only from the connector ([details](oauth.md#protocol-details)). The owner's approval page is not on this hostname: the metadata points the assistant's browser at the browser hostname, or at `https://localhost:7443` when none is enabled, and `GET /api/oauth/authorize` sends it on to **Settings → MCP access**. Without the browser hostname, a remote assistant can only be approved from a browser on the computer that runs DayByDay.

## Enable browser access

With an existing Docker connector, `./setup.sh` enables `daybyday.marcoslima.ca` by default. `./setup.sh --cloudflare` does the same when adding a connector. Setup keeps any saved browser hostname or explicit opt-out, including during recreation. Use `--no-web` to keep browser access local. Without a connector the app stays local.

Setup configures the app only. Check the Cloudflare route, DNS and Google redirect before relying on remote sign-in. Run commands on the installed computer in the checkout root with the original `DAY_HOME`. For a custom hostname, substitute it throughout.

1. Run `./daybyday tunnel status` and compare its saved hostname and origin with the published route in **Cloudflare → Networking → Tunnels**. Check the existing MCP route with `./daybyday tunnel check`. If there is no connector, [configure one](#configure-a-named-tunnel) first. Keep the current private port, MCP hostname, push audience and token.
2. In **Google Cloud → Google Auth Platform → Clients**, edit the [existing Web application client](google-calendar.md#create-a-web-client). Keep `https://localhost:7443/api/session/google/callback` and add `https://daybyday.marcoslima.ca/api/session/google/callback` under **Authorized redirect URIs**. Save both on the same client with no trailing slash. For remote schedule consent, register both callbacks on its [separate schedule client](google-calendar.md#check-task-schedules) too. Complete [ChatGPT sign-in](chatgpt.md#connect-chatgpt-to-the-app) on the installed computer.
3. Under **Caching → Cache Rules**, create a [cache bypass](https://developers.cloudflare.com/cache/how-to/cache-rules/create-dashboard/) for the entire browser hostname. Match `(http.host eq "daybyday.marcoslima.ca")`, choose **Cache eligibility → Bypass cache**, and ensure no other rule overrides it or browser cache headers. Disable logging of query strings, headers and bodies that could contain codes, cookies or keys. Require HTTPS at the edge and [redirect the HTTP entry page](#use-standard-browser-ports). Keep machine routes free of browser challenges, Access redirects, cookie requirements and rewrites.
4. In the same tunnel, [publish an application](https://developers.cloudflare.com/tunnel/concepts/routing/) for the browser hostname if it differs from the MCP hostname. Leave **Path** empty, select **HTTP**, use the exact private service from step 1, such as `app:8082`, and leave **HTTP Host Header** unset. Check that the DNS entry targets this tunnel. Leave the existing machine route untouched. If the hostnames already match, use the existing empty-Path route without adding another one.
5. Check the browser hostname in `./daybyday tunnel status`. If the app already serves the intended hostname, proceed to step 6. For an existing connector on a previous release with no saved browser choice, a [normal update](../operations/README.md#daily-operation) enables the default. The restart ends existing sessions.

   ```sh
   ./daybyday backup
   ./setup.sh
   ./daybyday doctor
   ./daybyday tunnel status
   ./daybyday tunnel check
   ```

   To change the hostname or re-enable access after opting out, [set the browser hostname and restart](#correct-a-saved-browser-hostname). The launcher reads the private `tunnel-web-hostname` setting and supplies `DAY_WEB_HOSTNAME` through the tunnel overlay. If an older installation has no saved browser hostname, `./daybyday up` alone keeps browser access local.

6. On another network, open `https://daybyday.marcoslima.ca/` in a private browser. Check for the setup form only on a new installation or **Sign in with Google** on a configured one. A signed-out visit to `https://daybyday.marcoslima.ca/api/questions` should return a JSON 401. Sign in as the owner, check the public callback returns to this hostname, then sign out. Confirm local sign-in still works separately. Verify machine access with [tool discovery](#give-a-client-access) and check Pub/Sub delivery independently. Connector health and a local probe alone cannot prove external browser access.

The [ingress](../../dotnet/DayByDay.Api.Host/Configuration/McpIngress.cs) checks the private port, original hostname, [Cloudflare headers](https://developers.cloudflare.com/fundamentals/reference/http-headers/) and the Docker peer for browser traffic. On distinct hostnames the machine host rejects the dashboard and the browser host rejects MCP and push. On a shared hostname `GET /` opens the browser entry and exact `POST /` still reaches MCP. Both MCP paths and the Gmail push target keep their own credentials. Scoped REST scripts stay on localhost.

## Correct a saved browser hostname

A previous setup may have saved a misspelling. If `GET /` returns HTTP 403 with `invalid_origin`, run `./daybyday tunnel status` and compare **Saved browser route** with the address in the browser. Setup preserves saved hostnames across updates.

1. Check the [Cloudflare route and Google Web client](#enable-browser-access). If the MCP hostname is already `daybyday.marcoslima.ca`, keep its single route with **Path** empty and **HTTP Host Header** unset. Leave the connector token, private port and Gmail push target unchanged.
2. In Google Cloud, replace any misspelled redirect URI with `https://daybyday.marcoslima.ca/api/session/google/callback`. Keep the localhost redirect. Update the schedule client too if you use remote schedule consent.
3. In the checkout on the installed computer, save the corrected browser hostname and restart. This ends browser sessions and briefly interrupts machine traffic.

   ```sh
   ./daybyday tunnel web --hostname daybyday.marcoslima.ca
   ./daybyday down
   ./daybyday up
   ./daybyday doctor
   ./daybyday tunnel status
   ./daybyday tunnel check
   ```

4. Open [DayByDay](https://daybyday.marcoslima.ca/) in a private browser. On a shared hostname, `GET /` should show the sign-in or setup page. The anonymous `POST /` from `tunnel check` should still receive the MCP 401 Bearer challenge. Start a new sign-in and confirm the Google callback returns to the corrected hostname.

## Use standard browser ports

Use `https://daybyday.marcoslima.ca/` on the internet. HTTPS defaults to port 443. Port 80 serves ordinary HTTP. Keep [both public ports at Cloudflare](https://developers.cloudflare.com/fundamentals/reference/network-ports/). The existing named tunnel still forwards to the private Docker service, such as `http://app:8082`. No router forwarding, public Docker port, certificate installation on another computer or port number in the browser address is needed.

When the trusted connector forwards an HTTP visit to the browser hostname, DayByDay returns a **301** to `https://daybyday.marcoslima.ca/` for `GET /` and `HEAD /` only. The destination uses the saved hostname and drops the query string. The redirect sets no cookies. Other HTTP requests, including Google callbacks and machine POSTs, are rejected. Always use HTTPS for sign-in, APIs and machine clients.

To handle the same redirect at the edge before the request enters the tunnel, optionally create a [Single Redirect](https://developers.cloudflare.com/rules/url-forwarding/single-redirects/create-dashboard/) in the Cloudflare zone. Under **Rules → Create rule → Redirect Rule**, select **Custom filter expression** and enter this expression.

```text
(http.host eq "daybyday.marcoslima.ca" and not ssl and http.request.uri.path eq "/" and http.request.method in {"GET" "HEAD"})
```

Set a **Static** target of `https://daybyday.marcoslima.ca/`, status **301**, and leave **Preserve query string** off. Deploy the rule. It matches the browser entry alone and leaves machine POSTs and OAuth exchanges alone.

From outside the host network, check the response without cookies. Expect a redirect to the exact HTTPS address on the first request, then a 200 entry page and a 401 on the private endpoint.

```sh
curl --disable --silent --show-error --head http://daybyday.marcoslima.ca/
curl --disable --silent --show-error --output /dev/null --write-out '%{http_code}\n' https://daybyday.marcoslima.ca/
curl --disable --silent --show-error --output /dev/null --write-out '%{http_code}\n' https://daybyday.marcoslima.ca/api/questions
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
5. In each remote client, replace `https://mcp.example.com/api/mcp` with your address from **Settings → MCP access**, `https://mcp.example.com/<user ID>`. The bare `https://mcp.example.com` keeps working for the owner. Keep the existing key and scopes. Local clients keep `https://localhost:7443/api/mcp`.

A [tunnel path filter](https://developers.cloudflare.com/tunnel/features/locally-managed-tunnels/configuration-file/) restricted to `/api/mcp` would exclude `POST /` and `POST /<user ID>`. The [private Docker listener](../../dotnet/DayByDay.Api.Host/Configuration/McpIngress.cs) handles the root and each user's address directly and still accepts `POST /api/mcp` for older clients. It serves an address only when the request line is exactly `/` followed by a canonical lower-case user ID, with no query or trailing slash. The same listener accepts the exact Gmail push path. Machine targets reject query strings. No URL rewrite, redirect, Docker restart or key rotation is required when only the route filter changes.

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

1. Open [local Settings](https://localhost:7443/) and select **MCP access**. Copy the remote endpoint, which carries your user ID. For a new client, grant only the permissions needed and save the key in the client's private credential store. Avoid putting secrets in URLs, shell history or logs.
2. Use Streamable HTTP at `https://mcp.example.com/<user ID>` with `Authorization: Bearer <key>`. See [MCP permissions and activity](mcp.md). The connector can be healthy with no key issued. All tool calls then fail authentication.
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
- **404 on a root or address POST.** Verify the dedicated hostname and [clear the Path field](#deliver-the-root-to-mcp). A healthy connector can still have a filter that excludes the root.
- **Gmail notifications fail with 401 or 403.** Check that the push subscription uses the endpoint from **Settings → Mail** exactly, authentication with the saved service account and an empty audience. Pub/Sub retries rejected deliveries.
- **403 or 404 on a GET.** Expected for a machine-only hostname. For `invalid_origin`, [check the saved browser hostname](#correct-a-saved-browser-hostname) and last restart. If the name is correct, verify that the Docker connector preserves the original Host header and supplies `X-Forwarded-Proto: https` and `CF-Connecting-IP`. For MCP, use the exact `POST /` or `POST /<user ID>` without a query or cookies. An interactive Access redirect prevents the credential-free route check.
- **401 on a client.** Check whether a key is active or has been rotated. The Cloudflare token cannot call tools. If a tool is missing, review its scopes.
- **No remote endpoint.** Check `./daybyday tunnel status`. The hostname is supplied to the app at startup. Use `./daybyday down` then `./daybyday up` after changing it.

To retire the connector, revoke the MCP key in local Settings, run `./daybyday tunnel disable` then `./daybyday down` and `./daybyday up`. Remove the published route in Cloudflare. Rotate a compromised tunnel token in the dashboard. The provider terminates remote HTTPS and can see MCP and Gmail push traffic. Disabling the tunnel also interrupts new Gmail notifications. Treat the provider account and token as sensitive.
