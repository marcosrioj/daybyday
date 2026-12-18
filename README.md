# DayByDay

DayByDay is a local personal organizer for Linux and macOS. Tasks, events, notes and routines work without an external account.

[First installation](#first-installation) · [Create my vault](#create-my-vault) · [Lost setup code](#lost-setup-code) · [Individual commands](#individual-commands)

**Already running?** Open **[https://localhost:7443/](https://localhost:7443/)**. Use HTTPS and the hostname `localhost`. Docker's IP address will fail the local access checks.

## First installation

From the repository root, run the [guided installer](docs/operations/README.md#guided-production-installation) as your own user in a private terminal. The first run needs internet access.

```sh
./setup.sh
```

1. Approve any missing host tools. Choose separate private folders for your recovery kit and encrypted backups. Both can be on this computer.
2. Save the **setup code** and fingerprints before pressing Return. [Configure browser trust](docs/operations/README.md#trust-https) using the certificate fingerprint.
3. Wait for the HTTPS check, then open [https://localhost:7443/](https://localhost:7443/). Setup has already started the services.

Setup restores dependencies, publishes .NET in Release, packages the production frontend and applies EF Core migrations. Docker runs PostgreSQL, the app and the encrypted backup worker. The app hosts the Watchdog, routine scheduler and [local MCP](docs/integrations/mcp.md). You do not need a host .NET SDK or Node.js.

## Create my vault

| Field | What to enter |
|---|---|
| **Setup code** | The 64 characters printed immediately below “Save this one-time setup code temporarily in your password manager.” [Lost it?](#lost-setup-code) |
| **Vault recovery key** | The full line inside the file named `key` in your recovery kit. The default path is `~/DayByDay/kit/key`. Open it in a private local viewer. Never enter `identity` in the browser. |
| **Passphrase** | Choose a unique phrase of 16–256 characters with at least six distinct characters. Use a different phrase from your computer password. |
| **Repeat passphrase** | Enter the same phrase again. |

Select **Create and open**. Discard the setup code. **Save the MCP key when shown.** It reads today's counts until replaced or revoked under **Settings → MCP access**. The vault must be unlocked for MCP access. [Remote access through Cloudflare Tunnel](docs/integrations/cloudflare-tunnel.md) is optional and exposes only MCP.

## Lost setup code

**Before creating the vault**, run `./setup.sh` again. If the app is running, answer **n** to restarting, then **y** to generating a replacement code. Select the original kit folder. The installer checks the recovery key and displays a new code once. The previous code stops working.

For the same operation on a running app without the installer, use the following command. Substitute your kit folder if you moved it.

```sh
./daybyday setup-code --kit "$HOME/DayByDay/kit"
```

**Missing `key`?** [Restore the original kit](docs/operations/README.md#replace-a-lost-setup-code) first. Replacing a setup code cannot recreate a recovery key. **Already created the vault?** Unlock it with your passphrase.

## Individual commands

These are independent operations. Run only the one you need. The examples use the default folders.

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
| Replace a lost setup code before vault creation | `./daybyday setup-code --kit "$HOME/DayByDay/kit"` |
| Lock the vault | `./daybyday lock` |
| Queue a backup after vault creation | `./daybyday backup` |
| Stop services while preserving the installation | `./daybyday down` |

See [updates and TLS renewal](docs/operations/README.md#maintenance-incidents-and-removal), [backup verification and recovery](docs/operations/recovery.md) and [tunnel commands](docs/integrations/cloudflare-tunnel.md). Review [tested environments](docs/verification.md) and rehearse recovery before entering personal data.

## Working on DayByDay

Start with the [agent instructions](AGENTS.md) and [documentation index](docs/README.md). Run all builds and tests locally using the [execution guide](docs/execution-guide.md#local-checks). Follow the [project naming rules](docs/backend/patterns.md#find-the-owning-project) and the [migration guide](docs/backend/tools/migration-tool.md). All .NET database operations use EF Core. Each of the four modules owns its migrations and the installer upgrades them together.
