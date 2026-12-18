# DayByDay documentation

This is the canonical index. Before starting work, read [AGENTS.md](../AGENTS.md) and follow the [execution guide](execution-guide.md) and [behaviour change playbook](behavior-change-playbook.md). Keep durable documentation under `docs/` and link new guides here.

| I want to | Start here |
|---|---|
| Understand what works | [Verification](verification.md), [implementation status](implementation-status.md), [remaining work](future/README.md) |
| Install and operate DayByDay | [Guided production installation](operations/README.md#guided-production-installation), [terminal inputs](operations/README.md#terminal-inputs), [browser address and HTTPS trust](operations/README.md#trust-https), [services and background workers](operations/README.md#daily-operation) |
| Connect to the local database | [PostgreSQL settings for DBeaver and port conflicts](operations/README.md#connect-to-postgresql-with-dbeaver) |
| Create a vault or generate a new recovery key | [Show both setup values in one command](../README.md#create-my-vault), [setup code and recovery key options](operations/README.md#setup-code-and-recovery-key), [individual commands](../README.md#individual-commands) |
| Store a recovery kit on this computer or a USB drive | [Encrypted recovery kits](operations/README.md#encrypted-recovery-kits), [encrypt an existing kit without changing keys](operations/README.md#encrypt-an-existing-kit) |
| Use the web interface | [Daily workflow and routines](business/README.md), [Web interface guide](frontend/README.md), [visual review](frontend/visual.md) |
| Protect the vault | [Threat model](security/daybyday-threat-model.md), [data and keys](security/README.md), [WebAuthn](security/webauthn.md) |
| Create or troubleshoot a backup | [Required services, vault setup and backup verification](operations/recovery.md#create-and-verify-a-backup) |
| Restore or move an installation | [Recovery drills and promotion](operations/recovery.md#isolated-restore-drill) |
| Test an external provider | [OneDrive](integrations/onedrive.md), [Google Calendar](integrations/google-calendar.md), [iCloud](integrations/icloud-calendar.md), [ChatGPT](integrations/chatgpt.md) |
| Configure an MCP client | [Automatic local MCP, initial key and permissions](integrations/mcp.md), [optional remote access through Cloudflare Tunnel](integrations/cloudflare-tunnel.md) |
| Understand a design decision | [Architecture](architecture/README.md), [source references](architecture/reference-map.md), [engineering practices](quality/ecc.md) |
| Implement a backend feature | [Backend and HTTP contracts](backend/README.md), [Querify conventions](backend/patterns.md), [OpenAPI](backend/openapi.json) |
| Organize projects or change a schema | [Project and namespace conventions](backend/patterns.md#find-the-owning-project), [EF Core migrations and deployment permissions](backend/tools/migration-tool.md) |
| Change behaviour and verify it | [Execution guide](execution-guide.md), [change playbook](behavior-change-playbook.md), [local verification](quality/local-verification.md) |
