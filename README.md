# DayByDay

DayByDay is a local personal organizer for Linux and macOS. Tasks, events, notes and routines work without an external account.

[First installation](#first-installation) · [Create my vault](#create-my-vault) · [Setup code and recovery key](#setup-code-and-recovery-key) · [Individual commands](#individual-commands)

**Already running?** Open **[https://localhost:7443/](https://localhost:7443/)**. Use HTTPS and the hostname `localhost`. Docker's IP address will fail the local access checks.

## First installation

From the repository root, run the [guided installer](docs/operations/README.md#guided-production-installation) as your own user in a private terminal. The first run needs internet access.

```sh
./setup.sh
```

1. Approve any missing host tools. Choose separate private folders for your recovery kit and encrypted backups. Both can be on this computer.
2. The terminal shows the **setup code** once. [Configure browser trust](docs/operations/README.md#trust-https) using the certificate fingerprint and press Return to start DayByDay.
3. Wait for the HTTPS check, then open [https://localhost:7443/](https://localhost:7443/). Setup has already started the services.

Setup restores dependencies, publishes .NET in Release, packages the production frontend and applies EF Core migrations. Docker runs PostgreSQL, the app and the encrypted backup worker. The app hosts the Watchdog, routine scheduler and [local MCP](docs/integrations/mcp.md). You do not need a host .NET SDK or Node.js.

## Create my vault

| Field | What to enter |
|---|---|
| **Setup code** | The 64-character code printed by the installer or [generated before registration](#setup-code-and-recovery-key). |
| **Vault recovery key** | The contents of the file named `key` in the selected kit folder. The default path is `~/DayByDay/kit/key`. |
| **Passphrase** | Choose a unique phrase of 16–256 characters with at least six distinct characters. Use a different phrase from your computer password. |
| **Repeat passphrase** | Enter the same phrase again. |

Select **Create and open**. The browser shows the MCP key once. It reads today's counts until replaced or revoked under **Settings → MCP access**. The vault must be unlocked for MCP access. [Remote access through Cloudflare Tunnel](docs/integrations/cloudflare-tunnel.md) is optional and exposes only MCP.

## Setup code and recovery key

**Before vault creation**, run `./daybyday setup-code` with the app running. The same menu appears when you rerun `./setup.sh` and answer **n** to the deployment prompt.

| Choice | Result |
|---|---|
| **0** or Return | Keep the current setup code and recovery key. |
| **1** | Verify the selected kit's `key` file and issue a new setup code. |
| **2** | Generate a recovery kit in a new or empty folder and display a new setup code. No previous key is required. |

To generate a new key directly, choose a new or empty folder and confirm when prompted.

```sh
./daybyday setup-code --new-kit "$HOME/DayByDay/kit"
```

Generating a [new kit](docs/operations/README.md#setup-code-and-recovery-key) briefly restarts the app. The old code and key stop working for registration. Enter the new code and the contents of the new `key` file in the [two browser fields](#create-my-vault). Once a vault exists, these setup options are unavailable.

## Individual commands

Run only the command you need. The examples use the default folders. See [what each prompt asks for](docs/operations/README.md#terminal-inputs) or run `./daybyday COMMAND --help`, for example `./daybyday setup-code --help`.

| Goal | Command |
|---|---|
| Check or install host tools only | `./setup.sh --prerequisites-only` |
| Check Docker, storage, port and certificates | `./daybyday doctor` |
| Run guided setup with the host tools already installed | `./daybyday start` |
| Prepare a new installation and leave it stopped | `./daybyday setup --kit "$HOME/DayByDay/kit" --backups "$HOME/DayByDay/backups"` |
| Build Release images without starting services | `./daybyday build` |
| Apply EF migrations and grants with the app and backup worker stopped | `./daybyday migrate` |
| Start the installed release, including migrations | `./daybyday up` |
| Find the web address and check services and MCP | `./daybyday status` |
| Verify the vault recovery key offline without displaying it | `./daybyday check-key --kit "$HOME/DayByDay/kit"` |
| Issue a new setup code with the existing recovery key | `./daybyday setup-code --kit "$HOME/DayByDay/kit"` |
| Generate a new recovery kit and setup code | `./daybyday setup-code --new-kit "$HOME/DayByDay/kit"` |
| Lock the vault | `./daybyday lock` |
| Queue a backup after vault creation | `./daybyday backup` |
| Stop services while preserving the installation | `./daybyday down` |

See [updates and TLS renewal](docs/operations/README.md#maintenance-incidents-and-removal), [backup verification and recovery](docs/operations/recovery.md) and [tunnel commands](docs/integrations/cloudflare-tunnel.md). Review [tested environments](docs/verification.md) and rehearse recovery before entering personal data.

## Working on DayByDay

Start with the [agent instructions](AGENTS.md) and [documentation index](docs/README.md). Run all builds and tests locally using the [execution guide](docs/execution-guide.md#local-checks). Follow the [project naming rules](docs/backend/patterns.md#find-the-owning-project) and the [migration guide](docs/backend/tools/migration-tool.md). All .NET database operations use EF Core. Each of the four modules owns its migrations and the installer upgrades them together.
