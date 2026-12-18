# Local installation and operation

By default DayByDay runs three long-lived containers. The web interface and API share Kestrel's HTTPS listener on port 8443, published on `127.0.0.1:7443`. [PostgreSQL](#connect-to-postgresql-with-dbeaver) listens on the same computer through `127.0.0.1:5432` and `127.0.0.1:15432`. The backup worker publishes no ports.

All three services share the internal `local` network. The app also uses a `web` bridge with outbound access for Google and Cloudflare signing keys. PostgreSQL uses a separate `db` bridge without outbound masquerading. Both publish only on IPv4 loopback. The app has a dedicated writable bind at `/run/google` for encrypted OAuth credentials. Its machine files and backups remain read-only. The installer creates the private `google` directory under the installation folder on first start or upgrade.

The optional [Cloudflare Tunnel](../integrations/cloudflare-tunnel.md) adds a connector with its own outbound network. It reaches the private MCP listener on port 8081 and the separately authorized web listener on port 8082. Neither port is published to the host.

The [automated drill](../../devops/local/docker/test-compose.py) on Docker Desktop for Linux included a restore after moving the local kit. Review the [test results and limits](../verification.md) before adding personal data.

## Guided production installation

From the checked-out repository, open a private terminal with recording disabled and run the [installer](../../setup.sh) as your normal user.

```sh
./setup.sh
```

1. Review the host package prompts. The installer checks Python 3.10+ with `cryptography`, OpenSSL 3, Docker Engine 28+, Compose and Buildx. The first publication downloads dependencies. Docker must be reachable by your user over a local Unix socket.
2. On a new installation, choose separate folders for the [encrypted recovery kit](#encrypted-recovery-kits) and encrypted backups. Enter an absolute path or use `~/` without shell quotes. Press Return for the suggested locations and the six-hour backup interval. Set `DAY_HOME` before launch if you want a different configuration folder. Keep that setting for future commands.
3. The [production image](../../devops/local/docker/App.Dockerfile) uses `npm ci` and Vite production mode for the frontend. The backend uses a locked NuGet restore and `dotnet publish -c Release`. The runtime serves the compiled web assets and ASP.NET Core API together with both .NET environment variables set to `Production`. Node, the SDK, source maps and debug symbols stay out of the runtime image.
4. At the hidden prompts choose and confirm your **kit passphrase**. The installer displays the setup code once, along with the backup verification and local CA fingerprints. Store the verification fingerprint separately. [Configure browser trust](#trust-https) after checking the local CA fingerprint. Press Return to check the backup mount, apply EF migrations and grants, start the services and verify HTTPS.
5. When the installer prints [https://localhost:7443](https://localhost:7443), open it. Run the printed `show-key` command in a private terminal and [create the vault](../../README.md#create-my-vault). The browser displays the [initial MCP key](../integrations/mcp.md#first-vault-key) once. The installer has already started the services, so skip the manual `up` step below.

### Host packages and Docker access

Run `./setup.sh --prerequisites-only` to check and install host tools without preparing images or starting DayByDay. Use `./daybyday doctor` to check Docker Engine access and `./daybyday start` to run the guided installation with those tools. The [individual commands](../../README.md#individual-commands) let you run each operation separately.

- On [Ubuntu](https://docs.docker.com/engine/install/ubuntu/) and [Debian](https://docs.docker.com/engine/install/debian/), the installer offers to install missing packages using APT. If Docker Engine is missing and Docker's package repository is unavailable, a separate prompt asks to add it. The installer checks the downloaded signing key against a pinned SHA-256 digest. If verification fails, check the official installation instructions before retrying. On Fedora the installer offers distribution packages through DNF.
- On macOS, the installer can use [Homebrew](https://docs.brew.sh/Installation) to install Python, [cryptography](https://formulae.brew.sh/formula/cryptography), [OpenSSL 3](https://formulae.brew.sh/formula/openssl@3) and [Docker Desktop](https://formulae.brew.sh/cask/docker-desktop). If Homebrew is needed, install it when prompted. Complete Docker Desktop's first launch in the app. Both launchers look for Homebrew's OpenSSL without changing your shell profile.
- If your package manager is unsupported, a plugin is missing or a tool is too old, follow [Prepare the machine](#prepare-the-machine) and rerun the installer. On Linux, if `docker info` fails with a permission error, review [Docker's post-installation instructions](https://docs.docker.com/engine/install/linux-postinstall/). Docker group membership grants root-level privileges. The installer leaves group membership unchanged. Never run DayByDay with sudo.

### Repeat runs

Use `./daybyday up` for ordinary startup after `./daybyday down`. Run `./setup.sh` again to publish the current checkout. It preserves the existing installation and asks before a deployment. Declining a restart leaves active services running. A publication failure leaves the old containers running. Before an upgrade, [verify a recent backup and rehearse recovery](recovery.md). If a tunnel is already configured, the installer warns that it will reconnect on startup. A new installation starts locally with the tunnel disabled.

If the installer finds configuration without its PostgreSQL volume, check `docker context show`. Docker Desktop and Docker Engine can use different local storage. Enter `INITIALIZE` only to finish a first installation that stopped before creating its database. If a vault already exists, switch back to the original local Docker context or [recover from a verified backup](recovery.md#move-to-another-machine-or-promote-a-backup).

If the installer stops, check the reported step and run `./daybyday status` for a configured installation. See [upgrade and recovery](#upgrade-the-application) for migration failures. Preserve the original folders and volume.

### Terminal inputs

Use a private terminal. At an interactive folder prompt, type an absolute path or a path starting with `~/`. Spaces are fine. Omit shell quotes and variables such as `$HOME`. On the command line, the shell expands `--kit "$HOME/DayByDay/kit"` before calling DayByDay.

| Prompt or command                                           | What to enter                                                                                                     | What happens                                                                                          |
| ----------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------- |
| Host package or Docker service approval                     | `y` to allow the stated action, `n` or Return to decline                                                          | If the system asks for sudo authorization, use your operating system credentials.                     |
| Recovery kit folder (new or empty)                          | A writable folder on this computer or a mounted USB drive                                                         | Setup writes one encrypted file, `recovery.dby`.                                                      |
| Encrypted backup folder                                     | A separate new or empty directory                                                                                 | The backup worker writes encrypted backups here.                                                      |
| Hours between automatic backups                             | A whole number from 1 to 168, or Return for 6                                                                     | Sets the backup interval in hours.                                                                    |
| New kit passphrase                                          | A unique phrase of 16–256 characters with at least six distinct characters, entered twice                         | Protects the kit. You need this phrase to open it again.                                              |
| Publish and restart                                         | `y` to deploy or `n` to keep the running version                                                                  | A running app can check setup status without restarting.                                              |
| Missing database volume                                     | Type `INITIALIZE` only for an unfinished first install                                                            | This creates an empty database. Check the Docker context first if you already had a vault.            |
| [Setup code and recovery key](#setup-code-and-recovery-key) | `0` or Return to keep both, `1` for a new code, `2` for a new kit and code                                        | Both replacements require confirmation before vault creation.                                         |
| Recovery kit folder (existing)                              | The folder containing `recovery.dby` or an [older kit](#encrypt-an-existing-kit)                                  | DayByDay asks for the kit passphrase when it reads an encrypted kit.                                  |
| `show-key`                                                  | Unlock the kit at the hidden prompt                                                                               | Verifies the key against the installation and displays it for the **Vault recovery key** field.       |
| `setup.sh --cloudflare` on first configuration              | Public hostname and hidden tunnel token                                                                           | Creates one Compose connector after local HTTPS is ready.                                             |
| `tunnel configure`                                          | The [Cloudflare Tunnel token](../integrations/cloudflare-tunnel.md#connect-the-installation) at the hidden prompt | Saves the local connector settings. Keep your MCP client key separate.                                |
| `restore --promote`                                         | Unlock the original kit, confirm the full backup ID and choose separate passphrases for the new vault and kit     | [Promotes a backup](recovery.md#move-to-another-machine-or-promote-a-backup) into a new installation. |
| `rotate-key`                                                | Unlock the kit for the restore drill and enter your current vault passphrase when asked                           | [Rotates the data key](recovery.md#rotate-the-data-key-offline) and revokes the MCP key.              |
| `renew`                                                     | Type `RENEW` to confirm                                                                                           | Replaces the local HTTPS certificate and CA. [Update browser trust](#renew-tls).                      |

Hidden prompts suppress typing feedback. Press Ctrl+C to cancel a prompt. Use `./daybyday --help` to list commands and `./daybyday restore --help` for an example of command-specific inputs.

### Encrypted recovery kits

DayByDay encrypts all [kit contents](recovery.md#format-and-limits) in `recovery.dby`. **The USB drive itself needs no encryption.** DayByDay leaves the drive's permissions alone. The kit folder needs no particular Unix owner, file mode or hard link support. You can also use a folder on this computer.

Choose a new or empty folder on the mounted drive. For example, enter `/media/alex/USB/DayByDay` on Linux or `/Volumes/USB/DayByDay` on macOS, replacing the sample mount path with the actual one. Use the **folder** as `--kit` even after you move the file. The installation does not record the path or need the drive for daily use or scheduled backups.

Keep the **kit passphrase** separate from the **vault passphrase** you choose in the browser. The terminal asks for the kit passphrase to open the file. The vault passphrase unlocks the app. Neither the setup code nor the vault passphrase can substitute for a missing kit passphrase.

When creating the vault, run `./daybyday show-key` in a private terminal and select the kit folder. You can also pass the folder directly. This example uses the default path.

```sh
./daybyday show-key --kit "$HOME/DayByDay/kit"
```

Copy only the displayed recovery key into **Vault recovery key**. The terminal may retain it in scrollback.

### Encrypt an existing kit

Older kits contain four separate files, `key`, `identity`, `verify.pem` and `verify.sha256`. The CLI can still read them. To keep the same keys and protect a copy, use a separate new or empty destination. This works without a running app or an installed vault.

```sh
./daybyday encrypt-kit --kit "$HOME/DayByDay/kit" --new-kit "$HOME/DayByDay/encrypted-kit"
```

Enter and confirm a kit passphrase. **Any plaintext originals remain readable.** The copy keeps the same vault recovery key, backup identity and verification key. It works with the same backups. To change a kit passphrase, use the encrypted folder as the source and choose another empty destination. Each encrypted copy still opens with its own passphrase.

On the matching installation, run `./daybyday check-key --kit "$HOME/DayByDay/encrypted-kit"` and [rehearse recovery](recovery.md#isolated-restore-drill) using the new folder. If unlocking fails, check the folder, file and kit passphrase before retrying.

### Setup code and recovery key

These choices apply only while the [local app](https://localhost:7443/) shows **Create my vault**. The CLI checks the vault state over HTTPS. It refuses replacements once an owner exists, even when the vault is locked.

**Display both values in one command.** With the app running, use a private terminal and the existing kit folder.

```sh
./daybyday setup-code --kit "$HOME/DayByDay/kit" --show-key
```

Unlock the kit once and confirm the replacement. The previous setup code stops working. The recovery key stays the same. Copy **Setup code** and **Vault recovery key** into the matching browser fields. Choose your own vault **Passphrase** in the browser and enter it again under **Repeat passphrase**. The kit passphrase stays in the terminal.

If you already have a valid code, use [`show-key`](#encrypted-recovery-kits) alone to keep it. The terminal may retain displayed credentials in scrollback.

Run `./daybyday setup-code` in a private terminal with the app running. The same menu appears when you rerun `./setup.sh` on an unfinished installation. If the app is running, answer **n** to the deployment prompt to use the installed release. If stopped, approve startup or run `./daybyday up` first.

| Choice          | Folder                            | Result                                                                                                                           |
| --------------- | --------------------------------- | -------------------------------------------------------------------------------------------------------------------------------- |
| **0** or Return | None                              | Keep the current code and kit.                                                                                                   |
| **1**           | Existing kit folder (`--kit`)     | Unlock the kit, verify the recovery key and replace only the setup code after confirmation. The app keeps running.               |
| **2**           | New or empty folder (`--new-kit`) | Confirm and choose a kit passphrase to generate a new recovery key, backup identity and setup code. No previous key is required. |

**Generate a new kit and code** with local Docker available. Supply a folder that meets the [installation path requirements](#prepare-the-machine). DayByDay leaves existing kit files untouched.

```sh
./daybyday setup-code --new-kit "$HOME/DayByDay/kit"
```

DayByDay briefly restarts the app to close pending registration requests and recreates the backup worker with the new encryption recipient. Once the change succeeds, the old recovery key and setup code no longer work for registration.

**Generate a code using the current key** by specifying the existing kit folder.

```sh
./daybyday setup-code --kit "$HOME/DayByDay/kit"
```

By default, both commands show only the new code. To display the new key as well when replacing both values, run `./daybyday setup-code --new-kit "$HOME/DayByDay/new-kit" --show-key` with a new or empty folder. For the interactive menu, run `./daybyday setup-code --show-key` and select option 1 or 2. A failed folder check or declined confirmation leaves the current code and key unchanged.

For a read-only check, `./daybyday check-key --kit "$HOME/DayByDay/kit"` compares the decoded key with the installation's digest offline. It does not display the key or test the backup identity. See [backup verification](recovery.md#isolated-restore-drill) for a full restore drill.

## Prepare the machine

1. Use a local Docker context over a Unix socket. The CLI blocks TCP and SSH contexts. Use a dedicated local account with a private session, screen lock and encryption on the workstation's system disk. Restrict Docker access to trusted administrators. Anyone who controls the daemon can read mounted secrets.
2. Use Linux or macOS on amd64 or arm64, a POSIX shell, Python 3.10 or later with `cryptography`, OpenSSL 3, Docker Engine 28 or later, Compose v2.24.4+ or v5 and BuildKit. The Engine version requirement addresses an [earlier loopback publishing issue](https://docs.docker.com/engine/network/port-publishing/). The [isolation overlay](../../devops/local/docker/compose.isolated.yml) needs Compose support for [`!reset` and `!override`](https://docs.docker.com/reference/compose-file/merge/#replace-value). The first build downloads images, packages, Rubik and tools. Daily local use requires no external login.
3. On Linux, use a non-root account with access to the local daemon. Bind mounts depend on matching UIDs and GIDs. The diagnostic check rejects [rootless Docker](https://docs.docker.com/engine/security/rootless/) with UID remapping until ACL support has been validated. Keep permissions private when troubleshooting.
4. On macOS, start Docker Desktop. In **Settings → Resources → File Sharing**, check that Docker can access the configuration and backup folders. The kit drive needs no Docker sharing. Use a current version of Python and put OpenSSL 3 ahead of LibreSSL on `PATH`. Check with `openssl version`. Operation on a Mac still needs validation.
5. Use canonical absolute paths outside the repository, without symbolic links. The CLI rejects common sync folder names such as OneDrive and Dropbox. Keep configuration (default `$HOME/.local/share/daybyday`, configurable through `DAY_HOME`), backups and the [recovery kit](#encrypted-recovery-kits) in three separate folders. None can contain another.
6. Choose new or empty destinations. Setup creates missing folders and secures empty configuration and backup folders owned by your account. Keep those two folders on a filesystem that supports private Unix permissions.
7. Reserve the three loopback ports for DayByDay. The web app uses `7443` and [PostgreSQL](#connect-to-postgresql-with-dbeaver) uses both `5432` and `15432`.

## Set up and start DayByDay

Run these commands from the project root in a private terminal with session recording disabled. Choose paths that suit your installation.

```sh
./daybyday doctor
./daybyday setup --kit "$HOME/DayByDay/kit" --backups "$HOME/DayByDay/backups" --hours 6
```

The diagnostic command reports architecture, port availability and versions. After setup, it also checks the certificate, free space and backup folder mount. Setup generates a random installation ID and uses protected files to keep secrets out of arguments and `.env` files. Short-lived containers check that the backup worker can write a temporary marker and the app can read it through a read-only mount. **The services stay stopped until you run `./daybyday up`.**

Running `./daybyday setup` again preserves the configuration. To [generate a new setup code or recovery kit](#setup-code-and-recovery-key), start the app first.

The configuration does not store the kit path. Pass the current folder to `--kit` for verification, restore or data key rotation.

### Trust HTTPS

Open **[https://localhost:7443/](https://localhost:7443/)**. Docker shows the port binding `127.0.0.1:7443`. A plain HTTP link to that port disconnects because the listener expects TLS. Using the IP address over HTTPS also fails because the [local access checks](../../dotnet/DayByDay.Api.Host/Middleware/LocalAccessMiddleware.cs) require the hostname `localhost`.

Setup creates a unique local certificate authority (CA), issues a localhost certificate valid for 180 days and discards the CA's private key. Compare the SHA-256 fingerprint of `app/ca.crt` in the configuration folder with the value shown by setup. Stop if they differ. Do not bypass certificate warnings or import a private key.

- **Chrome on Linux.** You can trust only this installation's server certificate in your account's [shared NSS database](https://chromium.googlesource.com/chromium/src/%2B/main/docs/linux/cert_management.md). Verify `app/tls.crt` against the checked CA with the command below. After a successful check, use the linked guide's `certutil -A` procedure with `app/tls.crt`, a unique nickname and the server trust flags `P,,`. Restart Chrome. To undo, remove only that nickname from the same database.
- **Firefox on Linux.** Go to **Settings → Privacy & Security → Certificates → View Certificates → Authorities → Import**. Select `app/ca.crt`, verify the DayByDay Local name and fingerprint, trust the CA to identify websites and restart Firefox. To undo, remove only this CA in the same panel. On managed machines, review the [distribution's instructions](https://ubuntu.com/server/docs/how-to/security/install-a-root-ca-certificate-in-the-trust-store/) before considering system-wide trust.
- **macOS.** Use Keychain Access to import the certificate into the login keychain. Open the imported CA, compare the fingerprint and [adjust trust](https://support.apple.com/guide/keychain-access/change-the-trust-settings-of-a-certificate-kyca11871/mac) for SSL. Close and confirm locally. To undo, delete this CA from the keychain. Firefox may require a separate import into the browser profile.

To verify the server certificate before trusting it, expect `OK` from OpenSSL.

```sh
app_dir="${DAY_HOME:-$HOME/.local/share/daybyday}/app"
openssl verify -CAfile "$app_dir/ca.crt" -verify_hostname localhost -purpose sslserver "$app_dir/tls.crt"
```

For a manual installation, start the services and check their status.

```sh
./daybyday up
./daybyday status
```

The `up` command checks HTTPS against the local CA and waits for a valid response from the session API before printing the URL. If it fails, use `status` to check that Docker published the port only on `127.0.0.1`. Port publishing still needs testing on macOS. Keep the host bound to loopback while troubleshooting.

Open [https://localhost:7443](https://localhost:7443) and [create the vault](../../README.md#create-my-vault) with the setup code, the key from `show-key` and a unique vault passphrase. The server tests recovery by opening an encrypted sentinel. Discard the setup code and add a sample task. Restart with `./daybyday down` followed by `./daybyday up`. The vault should start locked. Unlock it and check that the task is still there. Run a [restore drill](recovery.md#isolated-restore-drill) now.

### Daily operation

The `app` container starts [DayByDay.Operations.Worker.Business.Watchdog](../../dotnet/DayByDay.Operations.Worker.Business.Watchdog/HostedServices/WatchdogHostedService.cs) inside the .NET host. Every second it checks for lock requests and session expiry. While the vault is unlocked, it also sends pending planning notifications. The routine scheduler runs in the same host. Both continue when you close the browser and stop with the app. Only the backup worker has a separate container.

| Command                                           | Expected result                                                                                                                                                                                                     |
| ------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `./daybyday doctor`                               | Checks all three loopback ports and local conditions without reading business records. Occupied ports are expected while DayByDay runs.                                                                             |
| `./daybyday status`                               | Lists services and the last local restore drill. When the app runs, it shows the browser URL, identifies the hosted workers and checks local MCP. When PostgreSQL runs, it lists up to five recent backup requests. |
| `./daybyday check-key --kit "$HOME/DayByDay/kit"` | Checks the recovery key against this installation offline.                                                                                                                                                          |
| `./daybyday setup-code`                           | [Choose whether to generate a setup code or a complete new kit](#setup-code-and-recovery-key) before registration.                                                                                                  |
| `./daybyday lock`                                 | Queues a lock for the host to process at its next check. You can also use the lock button in the web interface.                                                                                                     |
| `./daybyday backup`                               | [Queues a backup](recovery.md#create-and-verify-a-backup) and returns its ID. Requires an existing vault, PostgreSQL and the backup worker. The app can be stopped.                                                 |
| `./daybyday down`                                 | Removes the project's containers and networks while preserving its volume and backups.                                                                                                                              |

Closing the browser leaves the services and lock timers running. Compose uses `unless-stopped`. Docker Desktop can start when you sign in if you enable that setting. The CLI leaves system startup settings unchanged. After sleep, the backup worker checks the last successful backup and catches up on a missed interval. Nothing runs while Docker or the machine is off.

### Connect to PostgreSQL with DBeaver

Starting DayByDay with `./setup.sh` or `./daybyday up` automatically publishes the live database on this computer. Run `./daybyday status` to check that the PostgreSQL container has both loopback bindings before entering credentials. In [DBeaver](https://dbeaver.com/docs/dbeaver/Database-driver-PostgreSQL/), create a **PostgreSQL** connection by host.

| Setting        | Value                                                                                                                                           |
| -------------- | ----------------------------------------------------------------------------------------------------------------------------------------------- |
| Host           | `127.0.0.1`                                                                                                                                     |
| Port           | `5432` by default. Existing clients can keep `15432`. Both reach the same database.                                                             |
| Database       | `daybyday`                                                                                                                                      |
| Authentication | Username and password                                                                                                                           |
| Username       | `dayapp`                                                                                                                                        |
| Password       | Contents of `${DAY_HOME:-$HOME/.local/share/daybyday}/app/database`                                                                             |
| SSL            | Disabled for this local connection only. Set the [JDBC driver property](https://jdbc.postgresql.org/documentation/ssl/) `sslmode` to `disable`. |

The default password file is `~/.local/share/daybyday/app/database`. If you set `DAY_HOME`, use that installation's `app/database` file. Enter its value only in the password field. Keep credentials out of URLs, screenshots, command arguments and logs. Select **Test Connection**. PostgreSQL uses [SCRAM](https://www.postgresql.org/docs/current/auth-password.html) for authentication. The database connection has no transport encryption. Keep both ports on loopback and use HTTPS for the web app.

The [`dayapp` role](../../devops/local/docker/permissions.sql) can write data. Use the connection for inspection and make changes through DayByDay. The database password cannot unlock the vault. Protected content stays encrypted in the tables, and [some metadata](../security/README.md#what-remains-visible) remains visible.

Disconnect all database clients before upgrades, migration or [key rotation](recovery.md#rotate-the-data-key-offline). The standalone `migrate` and `rotate-key` commands keep PostgreSQL on the internal network. Run `./daybyday up` after maintenance to resume normal access. A restore uses a separate database with no published ports.

**Port already in use.** Run `./daybyday doctor` and check `./daybyday status` for an existing installation. Check `docker ps` for another container. On Linux, `ss -ltnp` lists listening TCP sockets. On macOS, use `lsof -nP -iTCP -sTCP:LISTEN`. If an unrelated service occupies either database port, move or stop it only if you manage it, then retry startup. Both ports must be available even when DBeaver uses just one. Keep the database volume and credentials intact.

### Docker connector for remote access

For a new named tunnel, run `./setup.sh --cloudflare` and enter the hostname and hidden token when asked. For an existing connector, use `./setup.sh`. Both paths use the same Compose service. The launcher leaves host Cloudflare services alone. [Resolve a duplicate Linux service](../integrations/cloudflare-tunnel.md#resolve-intermittent-502-errors-with-two-connectors) before testing the [web route](../integrations/cloudflare-tunnel.md#point-the-tunnel-at-the-web-interface). The installer does not create a Cloudflare account, DNS record, tunnel in the dashboard or Access application.

### Optional remote MCP

Local MCP always starts with the app. Startup and `./daybyday status` check the local authentication challenge without sending a key. An endpoint can be running even when the vault is locked or the owner has revoked the key.

The local application needs no tunnel. Use the [MCP route](../integrations/cloudflare-tunnel.md#connect-the-installation) for a remote MCP client or the [Access-protected site](../integrations/cloudflare-tunnel.md#protect-the-web-interface) for a browser. These services use different private ports.

Run `./daybyday tunnel disable` to stop the connector and remove its saved token and hostname. Then run `./daybyday down` and `./daybyday up` to remove the private listener and network. The [shutdown and revocation guide](../integrations/cloudflare-tunnel.md#disable-replace-or-recover-access) explains how to remove the Cloudflare route and separately revoke the MCP key.

## Maintenance, incidents and removal

### Renew TLS

Run `./daybyday down`, remove trust for the previous server certificate or CA and run `./daybyday renew`. Type `RENEW` to confirm. Check the new fingerprint with the following command, then [configure browser trust](#trust-https) and run `./daybyday up`.

```sh
openssl x509 -in "${DAY_HOME:-$HOME/.local/share/daybyday}/app/ca.crt" -fingerprint -sha256 -noout
```

### Upgrade the application

Make a backup and complete a restore drill before changing versions. Keep the previous revision, images and configuration. The [Dockerfiles](../../devops/local/docker/) pin multi-architecture image indexes by digest. Recheck the indexes, target architectures and age hashes on upgrade. The base image supplies the Python and OpenSSL helper packages through apt without a frozen snapshot.

After updating the checkout, keep the existing installation user and configuration folder. Run the guided update from the repository root.

```sh
./setup.sh
./daybyday status
./daybyday tunnel status
```

Confirm **Publish this release and restart the running services?** when ready for a brief interruption. The installer builds the release before stopping the running services. It reuses the existing installation, data volume and configured tunnel. If the installer unexpectedly offers to initialize a new database, stop and verify the configuration folder and Docker context. Open [local HTTPS](https://localhost:7443/) and unlock again. For a remote browser, check the [Access application and route](../integrations/cloudflare-tunnel.md#protect-the-web-interface).

The manual update sequence is `./daybyday down`, `./daybyday build`, then `./daybyday up`. Use one update method per release. Run the diagnostics and check a sample routine. [Connect Google](../integrations/google-calendar.md) in the local interface. Earlier encrypted planning records remain available for recovery of the previous release. DayByDay does not automatically export them to Google. Upgrading from the original single-purpose MCP integration revokes its old key. To reconnect a client, review the [MCP scopes](../integrations/mcp.md#permission-scopes) and issue a new key under **Settings → MCP access**.

The `up` command applies EF migrations to all four schemas in one transaction. The separate `permissions` service then applies [grants and the offline key rotation function](../../devops/local/docker/permissions.sql). Both steps must succeed before the app and backup worker start. Both `up` and `migrate` require those services to be stopped. Use `./daybyday status` to check an already running installation. To run the two upgrade steps separately from startup, use `./daybyday migrate` after the build. See the [migration tool guide](../backend/tools/migration-tool.md) for the EF workflow and schema ownership.

If the EF transaction fails, it rolls back across all four schemas. A permissions failure can leave schema changes committed. Keep the app and backup worker stopped, correct the cause and rerun `./daybyday migrate`. To roll back across the introduction of EF histories, use the previous release with a verified pre-upgrade backup in a fresh destination. Keep the previous backup worker off the upgraded volume even if the app failed to start. That worker could include EF history in its data-only dumps and make them unrestorable.

### Maintain PostgreSQL

The [official PostgreSQL 19 image](https://hub.docker.com/_/postgres) mounts the volume at `/var/lib/postgresql` and stores data in `19/docker`. Never switch major versions on this volume in place. Test a migration separately with compatible tools and verify the application before planning the cutover. Recovery currently requires the same major version and recognized versions for all four schemas.

The initialization script installs [SCRAM and HBA rules](../../devops/local/docker/pg_hba.conf) and [database roles](../../devops/local/docker/roles.sql). Changing password files leaves passwords in an initialized database unchanged.

### Respond to an incident

Lock and stop the services, preserve the encrypted backup and manifest, and investigate on a trusted machine. If the signing key was exposed, treat subsequent backups as untrusted. If the decrypted kit was exposed, changing the vault passphrase cannot protect earlier backups. Revoke external access directly with each provider. For a [suspected tunnel compromise](../integrations/cloudflare-tunnel.md#disable-replace-or-recover-access), disable the connector, rotate its token, disconnect replicas and revoke the MCP key. Do not widen permissions to work around corruption, a mount failure or a full disk.

### Remove an installation

After a successful drill on another machine, disable any configured tunnel and retire its public route and credentials in Cloudflare. Use `down`, remove the CA and confirm the project ID in the local `config.json`. Delete that project's volume only when ready to discard the installation. Handle the configuration, kit and each backup separately according to your retention policy. Local deletion leaves remote files and older copies intact.
