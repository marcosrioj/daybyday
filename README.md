# DayByDay

DayByDay is a personal organizer for Linux and macOS. After unlocking the local vault, [connect Google Tasks and Google Calendar](docs/integrations/google-calendar.md) in **Settings → Integrations**. Google stores your tasks and events. Routines, execution history and vault settings stay local.

[Create my vault](#create-my-vault) · [First installation](#first-installation) · [Setup code and recovery key](#setup-code-and-recovery-key) · [Individual commands](#individual-commands)

**Already running?** Open **[https://localhost:7443/](https://localhost:7443/)**. Use HTTPS and the hostname `localhost`. Docker's IP address will fail the local access checks.

**Opening DayByDay from another device?** [Configure Cloudflare Access and the browser route](docs/integrations/cloudflare-tunnel.md#protect-the-web-interface). Run `./setup.sh --cloudflare` to add a named tunnel on first configuration. Regular `./setup.sh` updates reuse the saved Docker connector. The private web service is `http://app:8082`. [Diagnose a 502 or 403](docs/integrations/cloudflare-tunnel.md#verify-sign-in-and-troubleshoot).

**[Connect with DBeaver](docs/operations/README.md#connect-to-postgresql-with-dbeaver)** on `127.0.0.1:5432` using database `daybyday` and user `dayapp`. Existing connections on `127.0.0.1:15432` reach the same database. Both ports start automatically with DayByDay.

## Create my vault

**Need both the setup code and the recovery key?** With the app running and **Create my vault** on screen, run this command from the project root in a private terminal. Replace the default path with your [kit folder](docs/operations/README.md#encrypted-recovery-kits) if you chose another location.

```sh
./daybyday setup-code --kit "$HOME/DayByDay/kit" --show-key
```

Enter the **kit passphrase** once at the hidden prompt and confirm. The terminal displays both values. **The previous setup code stops working.** Your recovery key stays the same.

| Field                  | What to enter                                                                                                                                                 |
| ---------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Setup code**         | The new 64-character code displayed in the terminal.                                                                                                          |
| **Vault recovery key** | The recovery key displayed in the terminal.                                                                                                                   |
| **Passphrase**         | Choose a unique vault passphrase of 16–256 characters with at least six distinct characters. Keep it separate from your kit passphrase and computer password. |
| **Repeat passphrase**  | Enter the same phrase again.                                                                                                                                  |

Select **Create and open**. Save the one-time MCP key privately if you use [MCP](docs/integrations/mcp.md). The optional [Cloudflare Tunnel](docs/integrations/cloudflare-tunnel.md) has separate listeners for MCP and the [Access-protected web interface](docs/integrations/cloudflare-tunnel.md#protect-the-web-interface).

## First installation

From the repository root, run the [guided installer](docs/operations/README.md#guided-production-installation) as your own user in a private terminal. The first run needs internet access.

```sh
./setup.sh
```

1. Approve any missing host tools. Choose separate folders for your recovery kit and backups. The kit can go on this computer or an **unencrypted USB drive**. Choose and confirm a separate **kit passphrase**. DayByDay encrypts the kit in one file, `recovery.dby`.
2. The terminal shows the **setup code** once. [Configure browser trust](docs/operations/README.md#trust-https) using the certificate fingerprint and press Return to start DayByDay.
3. Wait for the HTTPS check, then open [https://localhost:7443/](https://localhost:7443/). Setup has already started the services.

Setup restores dependencies, publishes .NET in Release, packages the production frontend and applies EF Core migrations. Docker runs PostgreSQL, the app and the encrypted backup worker. The app hosts the Watchdog, routine scheduler and [local MCP](docs/integrations/mcp.md). You do not need a host .NET SDK or Node.js.

## Setup code and recovery key

**Before vault creation**, run `./daybyday setup-code` with the app running. The same menu appears when you rerun `./setup.sh` and answer **n** to the deployment prompt.

| Choice          | Result                                                                                                        |
| --------------- | ------------------------------------------------------------------------------------------------------------- |
| **0** or Return | Keep the current setup code and recovery key.                                                                 |
| **1**           | Unlock the existing kit, verify its recovery key and issue a new setup code.                                  |
| **2**           | Generate an encrypted kit in a new or empty folder and display a new setup code. No previous key is required. |

To generate a new key directly, choose a new or empty folder and confirm when prompted.

```sh
./daybyday setup-code --new-kit "$HOME/DayByDay/kit"
```

Generating a [new kit](docs/operations/README.md#setup-code-and-recovery-key) briefly restarts the app. The old code and key stop working for registration. Once a vault exists, these setup options are unavailable.

**Already have an older plaintext kit?** [Make an encrypted copy](docs/operations/README.md#encrypt-an-existing-kit) with `encrypt-kit`. This preserves your keys and works after vault creation. The original files stay unchanged and readable.

## Individual commands

Run only the command you need. The examples use the default folders. See [what each prompt asks for](docs/operations/README.md#terminal-inputs) or run `./daybyday COMMAND --help`, for example `./daybyday setup-code --help`.

| Goal                                                                                                                   | Command                                                                                         |
| ---------------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------- |
| Check or install host tools only                                                                                       | `./setup.sh --prerequisites-only`                                                               |
| Check Docker, storage, port and certificates                                                                           | `./daybyday doctor`                                                                             |
| Run guided setup with the host tools already installed                                                                 | `./daybyday start`                                                                              |
| Prepare a new installation and leave it stopped                                                                        | `./daybyday setup --kit "$HOME/DayByDay/kit" --backups "$HOME/DayByDay/backups"`                |
| Build Release images without starting services                                                                         | `./daybyday build`                                                                              |
| Apply EF migrations and grants with the app and backup worker stopped                                                  | `./daybyday migrate`                                                                            |
| Start the installed release, including migrations                                                                      | `./daybyday up`                                                                                 |
| Find the web address and check services and MCP                                                                        | `./daybyday status`                                                                             |
| Display a new setup code and the existing recovery key together                                                        | [Create my vault](#create-my-vault)                                                             |
| Verify the vault recovery key offline without displaying it                                                            | `./daybyday check-key --kit "$HOME/DayByDay/kit"`                                               |
| Encrypt a copy of an existing kit                                                                                      | `./daybyday encrypt-kit --kit "$HOME/DayByDay/kit" --new-kit "$HOME/DayByDay/encrypted-kit"`    |
| Export only the public [backup verification files](docs/integrations/onedrive.md#recover-without-the-old-installation) | `./daybyday export-verification --kit "$HOME/DayByDay/kit" --out "$HOME/DayByDay/verification"` |
| Issue a new setup code with the existing recovery key                                                                  | `./daybyday setup-code --kit "$HOME/DayByDay/kit"`                                              |
| Generate a new recovery kit and setup code                                                                             | `./daybyday setup-code --new-kit "$HOME/DayByDay/kit"`                                          |
| Lock the vault                                                                                                         | `./daybyday lock`                                                                               |
| Queue a backup after vault creation                                                                                    | `./daybyday backup`                                                                             |
| Stop services while preserving the installation                                                                        | `./daybyday down`                                                                               |

See [updates and TLS renewal](docs/operations/README.md#maintenance-incidents-and-removal), [backup verification and recovery](docs/operations/recovery.md) and [tunnel commands](docs/integrations/cloudflare-tunnel.md). Review [tested environments](docs/verification.md) and rehearse recovery before entering personal data.

## Working on DayByDay

Start with the [agent instructions](AGENTS.md) and [documentation index](docs/README.md). Run all builds and tests locally using the [execution guide](docs/execution-guide.md#local-checks). Follow the [project naming rules](docs/backend/patterns.md#find-the-owning-project) and the [migration guide](docs/backend/tools/migration-tool.md). All .NET database operations use EF Core. Each of the four modules owns its migrations and the installer upgrades them together.
