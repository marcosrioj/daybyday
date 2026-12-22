# Local installation and operation

## Prepare the machine

Use a private Linux or macOS account on an x86-64 or ARM64 computer. Keep TCP ports 7443 and 1456 on IPv4 loopback free for the app. Port 1456 receives the [ChatGPT sign-in](../integrations/chatgpt.md#connect-chatgpt-to-the-app) callback. The [OpenAI Platform](../integrations/openai.md#use-the-openai-platform) needs no port. Use one local Docker context. Run the project scripts from the checkout root as your regular user.

### Host packages and Docker access

The [installer](../../setup.sh) checks Python 3.10+, OpenSSL 3, Docker Engine 28+, Compose and Buildx. Run `./setup.sh --prerequisites-only` to prepare host tools separately. It asks before installing missing packages on supported systems. On macOS use Docker Desktop. On Linux use a local Docker Engine or Docker Desktop. Check `docker info` and `docker compose version` without sudo. The [CLI](../../devops/local/docker/cli.py) rejects remote contexts, rootless UID mapping and reserved user IDs. Membership of the Docker group carries host administration privileges.

The default installation location is `$HOME/.local/share/daybyday`. For a different location, export `DAY_HOME` as an absolute, private path outside the checkout and use the same environment each time. Avoid symbolic links, network drives and cloud sync. Docker Desktop must be able to share the folder. Use mode 0700 on directories and 0600 on private files.

## Guided production installation

```sh
./setup.sh
```

Enter the exact Gmail address of the one owner allowed to sign in and connect Google. For a new installation you may pass `--owner owner@gmail.com`. Keep the primary spelling of the address, including any dots. A normal update keeps the original owner. The browser cannot change it.

Without a connector, the app runs locally. To add a [Docker tunnel](../integrations/cloudflare-tunnel.md#configure-a-named-tunnel), run `./setup.sh --cloudflare`, enter the public MCP hostname and paste the token at the hidden prompt. Setup reuses an existing connector automatically. The connector accepts MCP requests with a Bearer key and [Gmail notifications](../integrations/gmail.md#receive-new-email) with a Google-signed token.

**With a connector, setup enables remote browser access by default.** On a new installation or an update with no saved browser choice, setup selects `daybyday.marcoslima.ca`. [Publish the route and register the Google callback](../integrations/cloudflare-tunnel.md#enable-browser-access) for that hostname. Setup leaves Cloudflare, DNS and Google settings unchanged. When updating with a connector, check the browser address or local-only setting in the terminal before confirming. If an earlier setup saved a misspelling, [correct the browser hostname](../integrations/cloudflare-tunnel.md#correct-a-saved-browser-hostname).

For local browser access only, use `./setup.sh --no-web` or `./setup.sh --cloudflare --no-web` when adding the connector. Later setup runs, including `--recreate`, keep a saved browser hostname or an explicit decision to disable browser access.

Setup builds the production web bundle and .NET host, provisions a PostgreSQL volume for new installations, applies [EF migrations and grants](../backend/tools/migration-tool.md) offline, starts the application and checks HTTPS. It starts a configured Docker connector last. If setup reports an incompatible installation, follow [recreation and rollback](recovery.md). Do not delete volumes to resolve an update error.

## Trust HTTPS

1. Verify the CA path and SHA-256 fingerprint printed by setup on this computer. The file is `app/ca.crt` under the installation directory. Compare with `openssl x509 -in "${DAY_HOME:-$HOME/.local/share/daybyday}/app/ca.crt" -noout -fingerprint -sha256`.
2. Import this public CA into the local browser's certificate authorities for websites. Firefox offers **Settings → Privacy & Security → Certificates → View Certificates → Authorities → Import**. With a system trust store, use the operating system certificate manager, for example Keychain Access on macOS. Never import or copy `tls.key`. Only trust the verified CA on your own computer.
3. Open [https://localhost:7443/](https://localhost:7443/). Use the exact hostname. On first use, choose the [Google Web client JSON](../integrations/google-calendar.md) and grant Tasks and Calendar access as the owner. When a client already exists, choose **Sign in with Google**. You can sign in even when planning access is disconnected. Use **Settings → Google** to reconnect it.

Run `./daybyday renew` to replace an expired certificate, confirm the prompt and replace the old browser trust entry. Restart with `./daybyday down` and `./daybyday up`.

## Daily operation

| Command                                            | Effect                                                                                                                  |
| -------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------- |
| `./daybyday status`                                | Show this project's services.                                                                                           |
| `./daybyday doctor`                                | Check Docker and the anonymous sign-in status over trusted local HTTPS.                                                 |
| `./daybyday down`                                  | Stop the project and keep the database and private files.                                                               |
| `./daybyday up`                                    | Reapply grants and start with existing images and saved browser settings.                                               |
| `./daybyday backup`                                | Export a private database dump and a tar of every stored attachment and backup file from the running services.          |
| `./setup.sh`                                       | Rebuild and update the current installation after confirmation.                                                         |
| `./daybyday tunnel status`                         | Show the saved machine and browser routes, private origin and Docker connector state.                                   |
| `./daybyday tunnel web --hostname web.example.com` | Save a [browser hostname](../integrations/cloudflare-tunnel.md#enable-browser-access) for the next start.               |
| `./daybyday tunnel web --disable`                  | Keep [remote browser access off](../integrations/cloudflare-tunnel.md#disable-browser-access-only) from the next start. |
| `./daybyday tunnel check`                          | Verify the anonymous Bearer challenge at the public root using system DNS.                                              |
| `./daybyday tunnel check --public-dns`             | Repeat the route check with [Cloudflare DNS](../integrations/cloudflare-tunnel.md#check-dns-separately).                |

If you changed only the tunnel's **Path** field, follow the [route check](../integrations/cloudflare-tunnel.md#deliver-the-root-to-mcp). The running connector receives that change without a rebuild.

For a manual snapshot of application records and Mail and OpenAI settings, use [Settings → Backups](recovery.md#restore-from-settings). Those archives and every attachment are kept in the [object store](../backend/object-storage.md), a `storage` service in the Compose project whose data is `DAY_HOME/storage`. The installer provisions the private `storage` and `openai` folders and the store's two keys (`app/storage-access-key` and `app/storage-secret-key`) on first use or upgrade. An earlier `chatgpt` folder is renamed to `openai` with its contents. The first start after an upgrade from a release that kept backups in `DAY_HOME/backups` and attachment bytes in the database copies both into the store once, and the old folder stays until you remove it ([how](../backend/object-storage.md#upgrade-from-files-and-database-bytes)). A new installation gets an empty `backups` folder for the same reason: the one-shot `files` service mounts it read-only. The CLI keeps its PostgreSQL exports and store tars under `exports` separately.

The owner runs the installation from [Admin](admin.md): sign-up, member limits, assistant access and Google sync are variables saved in the database and changed without a restart. The Compose file no longer passes those variables.

For a normal update, take a [database export](recovery.md), update the checkout and review the [browser defaults](#guided-production-installation) before running `./setup.sh`. It builds first, then stops services, migrates and restarts. Older format 2 installations gain Questions or [convert existing tags](../backend/tools/migration-tool.md#convert-existing-question-tags) in place when needed. The [migration and grants](../backend/tools/migration-tool.md#upgrade-and-recovery-guarantees) preserve earlier data and restrict access to the current schemas. Do not pass `--recreate` for updates. The update grants the application permission to [rename shared tags](../backend/tools/migration-tool.md#shared-tag-privileges). Confirm `./daybyday doctor` and check **Questions**, **Tags**, **Activity** and the [active MCP permissions](../integrations/mcp.md#permission-scopes). An existing connector starts automatically. Use `./daybyday build` to prepare images without starting services.

Updates preserve the configured client, integration grants, connector settings and machine keys. The launcher records previous configuration in `google/.configured` even when a legacy client is damaged. Keep that marker and the Google directory intact. See [recovery](recovery.md) if sign-in fails. Restarting the app ends all browser sessions. Each device signs in again.

## Maintenance, incidents and removal

Only the two loopback ports are published. Remote browsers use the optional connector. Complete the separate [ChatGPT sign-in](../integrations/chatgpt.md#connect-chatgpt-to-the-app) in a browser on the installed computer. PostgreSQL uses a private Unix socket with peer authentication and no TCP listener. DBeaver TCP connections are unavailable. No database credentials are needed. Do not publish additional Docker ports.

If startup fails, check free space, Docker context and file ownership, then `./daybyday status`. Treat logs as private. If the local app is unavailable during an incident, `./daybyday down` stops the connector too. For retirement, revoke Google and MCP access, remove any remote route and browser trust entry, then stop services. Private files and Docker volumes remain until you explicitly dispose of them. See [security](../security/README.md) and [rollback](recovery.md).
