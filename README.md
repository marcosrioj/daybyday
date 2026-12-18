# DayByDay

DayByDay is a local personal organizer for Linux and macOS. Tasks, events, notes and routines work without an external account. The web interface and API share a .NET host. Docker Compose also runs PostgreSQL and an encrypted backup service.

**Validation is ongoing.** Native PostgreSQL and Docker Desktop have been tested on Linux. Check the [verification record](docs/verification.md) and rehearse recovery before entering personal data. External provider integrations are optional command-line tools.

[MCP access](docs/integrations/mcp.md) starts disabled. For a remote client, an optional [Cloudflare Tunnel](docs/integrations/cloudflare-tunnel.md) can publish only `POST /api/mcp` on your own domain. Cloudflare can see the MCP key and content in transit. The web interface, key management and vault unlock stay local.

## Quick start

Use a non-root account, Docker Engine 28+ or Docker Desktop with Compose, Python 3.10+ and OpenSSL 3. The first build needs network access.

Set `--kit` to the absolute path of a private, new or empty folder. You can keep the recovery keys anywhere on the machine, including the same disk as the installation. Keep the folder separate from configuration and backups. You manage its location, protection and availability.

```sh
./daybyday doctor
./daybyday setup --kit "$HOME/DayByDay/kit" --backups "$HOME/DayByDay/backups"
```

Save the one-time setup code and verify the fingerprint. [Trust the local CA](docs/operations/README.md#trust-https), then start the services.

```sh
./daybyday up
```

Open [localhost](https://localhost:7443) and **create your vault before requesting a backup**. Enter a sample task. In **Routines**, choose **Simulate** and check **Runs**.

```sh
./daybyday status
./daybyday backup
./daybyday lock
```

Wait for the backup to finish and complete a [recovery drill](docs/operations/recovery.md). Stop the services with `./daybyday down` to keep the volume for the next start.

## Working on DayByDay

Start with the [agent instructions](AGENTS.md) and [documentation index](docs/README.md). Run all builds and tests locally using the [execution guide](docs/execution-guide.md#local-checks). Follow the [project naming rules](docs/backend/patterns.md#find-the-owning-project) and the [migration guide](docs/backend/tools/migration-tool.md). All .NET database operations use EF Core. Each of the four modules owns its migrations and the installer upgrades them together.
