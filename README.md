# DayByDay

DayByDay is a local personal organizer for Linux and macOS. Tasks, events, notes and routines work without an external account. The web interface and API share a .NET host. Docker Compose also runs PostgreSQL and an encrypted backup service.

**Validation is ongoing.** Native PostgreSQL and Docker Desktop have been tested on Linux. Check the [verification record](docs/verification.md) and rehearse recovery before entering personal data. External provider integrations are optional command-line tools.

[Local MCP](docs/integrations/mcp.md) starts automatically with the app at `https://localhost:7443/api/mcp`. Clients need a valid key and an unlocked vault. An optional [Cloudflare Tunnel](docs/integrations/cloudflare-tunnel.md) can publish only `POST /api/mcp` on your own domain. Cloudflare can see the MCP key and content in transit. The web interface, key management and vault unlock stay local.

## Quick start

From the checkout root on Linux or macOS, run the [production installer](docs/operations/README.md#guided-production-installation) as your own user in a private terminal. The first run needs internet access.

```sh
./setup.sh
```

The installer checks host tools, restores dependencies, publishes the .NET backend in Release and packages the production frontend. Docker runs PostgreSQL, the app and the encrypted backup worker. The app starts the Watchdog and routine scheduler automatically. No host .NET SDK or Node.js installation is required.

Choose separate private folders for the recovery kit and backups. Both can be on this computer. Save the one-time setup code and fingerprints. [Configure browser trust](docs/operations/README.md#trust-https) and open [https://localhost:7443/](https://localhost:7443/) to **create your vault before requesting a backup**. The web app requires HTTPS and the hostname `localhost`.

Creating a vault automatically issues a read-only MCP key for today's counts. **Save it when shown.** It has no automatic expiry. Replace or revoke it in **Settings → MCP access**.

Enter a sample task. In **Routines**, choose **Simulate** and check **Runs**.

```sh
./daybyday status
./daybyday backup
./daybyday lock
```

Wait for the backup to finish and complete a [recovery drill](docs/operations/recovery.md). Use `./daybyday down` to stop the services and `./daybyday up` to start the installed release again.

## Working on DayByDay

Start with the [agent instructions](AGENTS.md) and [documentation index](docs/README.md). Run all builds and tests locally using the [execution guide](docs/execution-guide.md#local-checks). Follow the [project naming rules](docs/backend/patterns.md#find-the-owning-project) and the [migration guide](docs/backend/tools/migration-tool.md). All .NET database operations use EF Core. Each of the four modules owns its migrations and the installer upgrades them together.
