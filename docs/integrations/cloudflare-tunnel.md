# Cloudflare Tunnel

The default installation listens on localhost. Run a single Cloudflare connector for DayByDay, using the [Compose tunnel service](../../devops/local/docker/compose.tunnel.yml). The connector can forward to two private Docker listeners. Keep both container ports unpublished. The [MCP endpoint](mcp.md) accepts only `POST /api/mcp` on `http://app:8081`. Browser access requires a separate Access application, a matching local policy and `http://app:8082`. A healthy connector alone cannot provide web access.

## Protect the web interface

The browser route is **HTTPS → Cloudflare Access → Docker tunnel → `http://app:8082`**. Use one published route for the whole browser hostname. Leave MCP local on this installation. No host service, host networking, port forwarding or additional proxy is required.

Use this option only if you trust Cloudflare and your account administrators with the application traffic, including your vault passphrase, decrypted content and Google records. Cloudflare terminates HTTPS. Restrict access to the owner's identity with MFA. Keep your recovery material, Google client secret and tunnel token private.

### Check the existing installation

Run the following commands on the DayByDay computer, from the repository root with the same user and `DAY_HOME` as the installer.

```sh
./daybyday status
./daybyday tunnel status
```

Open [the local interface](https://localhost:7443/) and finish creating the vault there. For an older release, follow the [upgrade guide](../operations/README.md#upgrade-the-application). When the connector is healthy, reuse it. Find **Docker tunnel hostname** in the status output. Use that hostname in place of `planner.example.com` throughout this guide.

If the connector is already configured, `./setup.sh` reuses its token and web policy during upgrades. Skip the next command. If starting without a saved connector, [create a remotely managed named tunnel](https://developers.cloudflare.com/tunnel/get-started/) under **Networking → Tunnels**. Skip any host installation command. Run the guided installation or update with this option.

```sh
./setup.sh --cloudflare
```

Enter the public hostname without a scheme or path. At the hidden prompt, paste only the named tunnel token from the tunnel's **Overview**. On first configuration, the installer validates the token format before building and saves it privately for Compose. A saved connector takes precedence on later runs. The installer waits for local HTTPS before starting the Docker connector. It never installs, starts or enables a host Cloudflare service. The dashboard still owns the Access policy and published route.

### Resolve intermittent 502 errors with two connectors

An installation can alternate between HTTP 502 and a DayByDay response even while the Docker connector is healthy. [Cloudflare can forward requests to multiple connectors for one tunnel](https://developers.cloudflare.com/cloudflare-one/networks/connectors/cloudflare-tunnel/configure-tunnels/tunnel-availability/). The service name `app` resolves inside the Compose network. A second connector running directly on the Linux host normally cannot resolve it. This explains a host connector error containing `lookup app`. Changing only the port leaves that DNS problem in place.

1. In **Networking → Tunnels**, open the named tunnel and check its connectors. Count separate connector instances. A single instance can have multiple connections. Confirm the Docker connector is healthy with `./daybyday tunnel status`.
2. Check the Linux service with the commands below. A running service alone does not establish that it belongs to this tunnel. Compare its connector ID in the dashboard or check locally for this hostname and a matching error time. Keep service logs private.

```sh
systemctl is-active cloudflared
systemctl is-enabled cloudflared
```

3. If the Linux service is a duplicate for this dedicated tunnel, confirm no other site, private network or administrative session depends on it. Work from the host terminal. Stop just that duplicate and leave the Docker connector running.

```sh
sudo systemctl stop cloudflared
./daybyday tunnel status
```

4. Confirm the Docker connector stays healthy and the dashboard shows the expected connector. Repeat the browser check several times. Until the web route and Access application are ready you may see HTTP 403. If another service was affected, restore the Linux connector with `sudo systemctl start cloudflared` and use a dedicated tunnel for DayByDay.
5. After confirming the duplicate is unnecessary, prevent it from returning after reboot with `sudo systemctl disable cloudflared`. To restore a previously enabled service, run `sudo systemctl enable --now cloudflared`. Keep the named tunnel, its DNS entry and its Docker connector intact. Do not run `./daybyday tunnel disable` to remove the host duplicate.

### Create the Access application

1. In the [Cloudflare dashboard](https://dash.cloudflare.com/), select the account that owns the domain. If necessary, [set up Zero Trust](https://developers.cloudflare.com/cloudflare-one/setup/) and choose a team name.
2. Go to **Zero Trust → Access controls → Applications → Create new application → Self-hosted and private**. Name it **DayByDay**. Select **Add public hostname**. Use the same hostname as the tunnel, for example subdomain `planner` and domain `example.com`. Leave the path empty to cover the whole site, including the API, scripts and WebSockets.
3. Under **Access policies**, create or select a policy with action **Allow**. Under **Include → Emails**, enter only the owner's verified email address. Check all matching policies and remove unintended access to this site. Avoid **Everyone**, domain-wide rules and **Bypass**. Choose a login provider the owner can use, require MFA and save the application. See [Cloudflare's public application guide](https://developers.cloudflare.com/cloudflare-one/access-controls/applications/http-apps/self-hosted-public-app/).
4. Under **Zero Trust → Settings → Team name and domain**, copy the [team name](https://developers.cloudflare.com/learning-paths/clientless-access/initial-setup/create-zero-trust-org/). For `example.cloudflareaccess.com` the value is `example`.
5. Go back to **Access controls → Applications → DayByDay → Edit → Additional settings**. Copy the [Application Audience (AUD) tag](https://developers.cloudflare.com/cloudflare-one/access-controls/applications/http-apps/authorization-cookie/validating-json/#get-your-aud-tag). It has 64 hexadecimal characters. The application ID, account ID, tunnel ID, tunnel token and browser cookies are different values.

### Activate the web listener

Run this in the same terminal. At each prompt paste the corresponding value from Cloudflare, then press Return.

```sh
printf 'Zero Trust team name: '
read -r team
printf 'DayByDay Application Audience (AUD): '
read -r audience
./daybyday tunnel web --team "$team" --audience "$audience"
unset team audience
./daybyday tunnel status
```

Expect **Web Access policy saved.** The policy uses the hostname already configured in DayByDay. No rebuild, restart or second connector is needed. Repeat this step after changing the team, recreating the Access application or replacing the tunnel configuration.

The [web listener](../../dotnet/DayByDay.Api.Host/Configuration/AccessIngress.cs) verifies the [Access application JWT](https://developers.cloudflare.com/cloudflare-one/access-controls/applications/http-apps/authorization-cookie/validating-json/) on every request, including static files and WebSocket upgrades. It checks the hostname, team issuer, audience, signature, lifetime and user identity. Access policies determine which email addresses are allowed. The app reads the local policy from a private file and denies requests with missing or invalid credentials.

### Point the tunnel at the web interface

In **Networking → Tunnels**, select the running named tunnel. Under **Routes**, edit the published application for this hostname. If there is no route, add a **Published application**. Save these values.

| Field            | Value                                                            |
| ---------------- | ---------------------------------------------------------------- |
| Public hostname  | The exact Access hostname, for example `planner.example.com`     |
| Path             | Empty                                                            |
| Service type     | HTTP                                                             |
| URL              | `app:8082` or `http://app:8082` if the field includes the scheme |
| HTTP Host Header | Empty, preserve the original public hostname                     |
| Browser address  | `https://planner.example.com/`                                   |

The connector resolves `app` on the private Compose network. The public connection uses HTTPS. Keep the private Docker ports unpublished. Avoid wildcard routes, Host overrides and rewrites. Bypass caching for this hostname and leave HTML and scripts unchanged. Enforce HTTPS at the edge. Replace a previous full-host route to `app:8081`. Avoid leaving a second matching rule ahead of the new route. Use the [local MCP endpoint](mcp.md#configure-a-client) for MCP clients.

### Verify sign-in and troubleshoot

Open the public HTTPS address in a private browser window on another device. Expect Cloudflare sign-in, then the DayByDay unlock screen. Check that the policy denies other identities. Sign in with the allowed identity, unlock the vault, confirm Today loads, then lock it. A successful Cloudflare login alone never unlocks DayByDay.

| Observation                                                                                                                                  | What to check                                                                                                                                                                                                                |
| -------------------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Local HTTPS fails                                                                                                                            | Check `./daybyday status`, then [local HTTPS trust](../operations/README.md#trust-https).                                                                                                                                    |
| [Cloudflare 502](https://developers.cloudflare.com/cloudflare-one/networks/connectors/cloudflare-tunnel/troubleshoot-tunnels/common-errors/) | Confirm the app is running, the connector is healthy and the origin is HTTP on `app:8082`. Inside the connector, `localhost` means the connector itself.                                                                     |
| Intermittent 502 mixed with DayByDay responses                                                                                               | [Check for a duplicate host connector](#resolve-intermittent-502-errors-with-two-connectors). All replicas must be able to reach the same origin.                                                                            |
| No Access sign-in in a fresh browser                                                                                                         | Check the hostname, empty path, login provider and matching Access policies. Verify that the hostname resolves to the intended tunnel.                                                                                       |
| HTTP 403 with `invalid_origin` at the root                                                                                                   | Check for a route to the MCP or local HTTPS port, a Host override or a rewrite. Verify the public address uses HTTPS.                                                                                                        |
| HTTP 403 with `access_denied` after sign-in                                                                                                  | Verify the team name and AUD, repeat the activation command, check the host clock and allow the app to reach the team's signing key endpoint over HTTPS. Local administration routes are intentionally unavailable remotely. |
| `./daybyday tunnel check` fails                                                                                                              | This command tests the MCP Bearer challenge only. Test the browser route in a private window.                                                                                                                                |

[Google linking](google-calendar.md), initial setup, MCP key management, security changes and backups require [localhost](https://localhost:7443/). An existing localhost WebAuthn credential cannot authenticate on a different domain. Keep the second factor enabled and use localhost in that case.

To withdraw web access, run `./daybyday tunnel web-disable` and then `./daybyday lock` to request a vault lock. Remove the browser route in Cloudflare before removing the Access application. Disabling or replacing the tunnel clears the local web policy.

The remaining sections describe an alternative setup for a dedicated remote MCP endpoint. Skip them for a browser-only hostname.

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

1. Open [the local app](https://localhost:7443), unlock the vault and review **Settings → MCP access**. An existing valid MCP key works for both endpoints. If no active key exists, [generate a key](mcp.md#configure-a-client) with only the permissions required. Start with **Daily status** and a short expiry for a synthetic check.
2. Configure the remote client with the exact HTTPS endpoint from `tunnel status`, the [MCP transport settings](mcp.md#configure-a-client) and the MCP key in its secret store. Keep TLS verification enabled and cookies off. The tunnel token stays on the installation.
3. If you have chosen to activate remote access, use synthetic records and start with discovery and `today_get`. Lock the vault in the local app and confirm that subsequent calls fail. Do not use real writes to check connectivity. Review [scope effects](mcp.md#permission-scopes) before enabling a write scope.

A normal `./daybyday down` stops the connector and retains its configuration. The next `./daybyday up` reconnects using the same hostname and token. Unlock the vault locally after startup. A valid MCP key does not need rotation just because the tunnel or computer restarted. The endpoint is unavailable while the machine is asleep, offline or stopped.

## Disable, replace or recover access

Run the following command to stop and remove the connector immediately and delete the saved hostname, connector token and any local web policy.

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
