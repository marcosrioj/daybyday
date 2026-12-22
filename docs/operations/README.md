# Local installation and operation

## Prepare the machine

Use a private Linux or macOS account on an x86-64 or ARM64 computer. Keep TCP port 7443 on IPv4 loopback free for the app. The [OpenAI Platform](../integrations/openai.md#use-the-openai-platform) needs no port. Use one local Docker context. Run the project scripts from the checkout root as your regular user.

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
3. Open [https://localhost:7443/](https://localhost:7443/). Use the exact hostname. Choose **Sign in with Google** as the owner. If the page says that Google is not set up on this host, [give the host its client](#give-the-host-its-settings). You can sign in even when planning access is disconnected. Use **Settings → Google** to connect Tasks and Calendar or to reconnect them.

Run `./daybyday renew` to replace an expired certificate, confirm the prompt and replace the old browser trust entry. Restart with `./daybyday down` and `./daybyday up`.

## Give the host its settings

The backend keeps no private folder and no private file. Every setting is an environment variable, and everything that belongs to a user is a row in PostgreSQL or an object in the [object store](../backend/object-storage.md). The installer and two commands put the settings where Compose finds them, and `./daybyday up` passes them to the application as environment variables. The application container has no volume.

| Variable                                                              | Set by                                            | Meaning                                                                                                         |
| --------------------------------------------------------------------- | ------------------------------------------------- | --------------------------------------------------------------------------------------------------------------- |
| `DAY_OWNER_EMAIL`                                                     | `./setup.sh --owner` (`app/owner-email`)          | The Gmail address that may become the owner.                                                                    |
| `DAY_GOOGLE_CLIENT_ID`, `DAY_GOOGLE_CLIENT_SECRET`                    | `./daybyday google configure --client FILE`       | The [Google Web client](../integrations/google-calendar.md#give-the-client-to-the-host) for sign-in and Google. |
| `DAY_GOOGLE_SCHEDULE_CLIENT_ID`, `..._SECRET`                         | You, in `day.env`                                 | Optional second client for [task schedules](../integrations/google-calendar.md#check-task-schedules).           |
| `DAY_OPENAI_API_KEY`, `DAY_OPENAI_MODEL`, `DAY_OPENAI_REASONING`      | `./daybyday openai configure --model MODEL`       | The [one OpenAI Platform key](../integrations/openai.md) and its model for everyone.                            |
| `DAY_VAULT_KEY`                                                       | The installer, once (`app/vault-key`)             | Encrypts every stored Google grant. Keep it separate from database exports.                                     |
| `DAY_TLS_CERT`, `DAY_TLS_KEY`                                         | The installer (`app/tls.crt`, `app/tls.key`)      | The local HTTPS certificate and key as PEM text. Kestrel builds the certificate in memory.                      |
| `PGHOST`, `PGPORT`, `PGDATABASE`, `PGUSER`, `PGPASSWORD`, `PGSSLMODE` | Compose; passwords from `app/database-*-password` | The database connection. `dayapp` runs the application and `migrator` runs migrations and grants.               |
| `DAY_STORAGE_ACCESS_KEY`, `DAY_STORAGE_SECRET_KEY`                    | The installer (`app/storage-*-key`)               | The keys of the [object store](../backend/object-storage.md).                                                   |

`DAY_HOME/day.env` holds the owner's choices, one `NAME=value` line each: the two Google client pairs and the three OpenAI values. It has mode `0600`, accepts no other name and is never mounted into a container. The installer files under `DAY_HOME/app` have the same mode and belong to this computer. Each value is read when a command starts Compose and passed to that one process. Nothing is written to Compose's own environment file, and `docker compose config` never prints a secret from the repository.

The [Admin guide](admin.md#what-stays-a-host-setting) lists every other variable. Settings the owner adjusts at run time are Admin variables saved in the database. The values above are host bootstrap, so a change needs `./daybyday up`.

## Daily operation

| Command                                            | Effect                                                                                                                  |
| -------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------- |
| `./daybyday status`                                | Show this project's services.                                                                                           |
| `./daybyday doctor`                                | Check Docker and the anonymous sign-in status over trusted local HTTPS.                                                 |
| `./daybyday google configure --client FILE`        | Save the Google Web client in `day.env`. Run `./daybyday up` to apply it.                                               |
| `./daybyday openai configure --model MODEL`        | Save the model, an optional `--reasoning` level and the key typed at a hidden prompt. Run `./daybyday up` to apply it.  |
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

For a manual snapshot of application records and mail settings, use [Settings → Backups](recovery.md#restore-from-settings). Those archives and every attachment are kept in the [object store](../backend/object-storage.md), a `storage` service in the Compose project whose data is `DAY_HOME/storage`. The installer provisions the private `storage` folder, the store's two keys (`app/storage-access-key` and `app/storage-secret-key`), the two database passwords and the vault key on first use or upgrade, and never replaces them. The CLI keeps its PostgreSQL exports and store tars under `exports` separately.

The owner runs the installation from [Admin](admin.md): sign-up, member limits, assistant access and Google sync are variables saved in the database and changed without a restart. The Compose file no longer passes those variables.

For a normal update, take a [database export](recovery.md), update the checkout and review the [browser defaults](#guided-production-installation) before running `./setup.sh`. It builds first, then stops services, migrates and restarts. Older format 2 installations gain Questions or [convert existing tags](../backend/tools/migration-tool.md#convert-existing-question-tags) in place when needed. The [migration and grants](../backend/tools/migration-tool.md#upgrade-and-recovery-guarantees) preserve earlier data and restrict access to the current schemas. Do not pass `--recreate` for updates. The update grants the application permission to [rename shared tags](../backend/tools/migration-tool.md#shared-tag-privileges). Confirm `./daybyday doctor` and check **Questions**, **Tags**, **Activity** and the [active MCP permissions](../integrations/mcp.md#permission-scopes). An existing connector starts automatically. Use `./daybyday build` to prepare images without starting services.

Updates preserve the saved client and OpenAI settings in `day.env`, the vault key, the database passwords, connector settings and machine keys. Restarting the app ends all browser sessions. Each device signs in again. See [recovery](recovery.md) if sign-in fails.

**Upgrading from a release that kept private folders.** Earlier releases kept the Google client and grants, the MCP key, the OpenAI settings, each member's Gmail state and a `user-grants.key` in folders under `DAY_HOME` (`google`, `mcp`, `openai`, `chatgpt`) and mounted them into the container. This release never reads them. Nothing is imported from them, and signing in with ChatGPT no longer exists. After the first `./daybyday up`:

1. Run `./daybyday google configure --client FILE` with the same Web client, then `./daybyday up`. The migration drops `security.openai_keys` and creates `security.user_documents` and `security.mcp_idempotency`.
2. Run `./daybyday openai configure --model MODEL` for the one Platform key and apply it.
3. Sign in as the owner and connect Google under **Settings → Google**. Every member connects Google again, because the old grants were sealed with a key that this release does not use. The installer generates the new `DAY_VAULT_KEY`.
4. Enter the mail settings again under **Settings → Mail** or restore a [Settings backup](recovery.md#restore-from-settings) that holds them, and generate a new MCP key. Gmail's cursor and the reviewed message IDs start fresh.
5. Remove the folders once everything works. They hold plaintext secrets, so delete them privately and keep a copy elsewhere only if you may need to roll back. The `backups` folder of a still earlier release was copied into the store by that release's own upgrade. This release no longer has that step, so do not remove it before you have a [database export](recovery.md#export-a-current-database) from a release that copied it.

## Maintenance, incidents and removal

Only loopback port 7443 is published. Remote browsers use the optional connector. PostgreSQL has no published port and no listener outside its own `database` Docker network, which is internal. It accepts only SCRAM password logins from the application and the migration tools. DBeaver TCP connections from the computer are unavailable. Do not publish additional Docker ports. Complete OpenAI setup with the host command, never in a browser.

If startup fails, check free space, Docker context and file ownership, then `./daybyday status`. Treat logs as private. If the local app is unavailable during an incident, `./daybyday down` stops the connector too. For retirement, revoke Google and MCP access, remove any remote route and browser trust entry, then stop services. Private files and Docker volumes remain until you explicitly dispose of them. See [security](../security/README.md) and [rollback](recovery.md).
