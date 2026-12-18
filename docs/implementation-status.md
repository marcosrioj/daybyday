# Current behaviour

| Area               | Available                                                                                                               | Depends on                                                                                             |
| ------------------ | ----------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------ |
| Workspace          | Local access without login, [action links](frontend/README.md#local-routes), settings and themes                        | Local Docker and trusted HTTPS                                                                         |
| Tasks and calendar | [Dashboard and future tasks](frontend/README.md#today-and-upcoming-events), deadlines, subtasks and event series        | [Google Web client and consent](integrations/google-calendar.md)                                       |
| Automation         | Schedules, simulations, run history and [bulk changes](frontend/README.md#review-several-records)                       | Running host and Google access for live task counts                                                    |
| MCP                | Scoped tools, local key management, interaction details and optional remote access at the HTTPS root                    | [MCP settings](integrations/mcp.md) and optional [Docker connector](integrations/cloudflare-tunnel.md) |
| Questions          | [Tagged answers](business/questions.md), text search, open questions, tag suggestions, counts and local REST operations | PostgreSQL and opt-in knowledge scopes on MCP                                                          |
| Activity           | Local history, filters and linked additions via UI, REST or MCP                                                         | PostgreSQL and relevant scopes for Bearer clients                                                      |
| Database           | Settings backups, download, validated upload, confirmed restore with a safety copy and isolated CLI recovery            | [Private storage and compatible file](operations/recovery.md#choose-a-backup)                          |

The web interface and REST endpoints stay on the local computer. The application has no local password, passphrase, second factor, Notes module or local task replica. iCloud password access and encrypted OneDrive backup transfer are retired. See [verification](verification.md) and [remaining checks](future/README.md).
