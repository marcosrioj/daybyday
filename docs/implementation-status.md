# Current behaviour

| Area               | Available                                                                                                               | Depends on                                                                                             |
| ------------------ | ----------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------ |
| Workspace          | Direct local access with no login, themes, routines and settings                                                        | Local Docker and trusted HTTPS                                                                         |
| Tasks and calendar | Native task records and primary calendar events                                                                         | [Google Web client and consent](integrations/google-calendar.md)                                       |
| Automation         | Paused sample routines, previews, simulations and run history                                                           | Running host and Google access for live task counts                                                    |
| MCP                | Scoped tools, interaction details, local key management and revocation                                                  | [MCP settings](integrations/mcp.md) and optional [Docker connector](integrations/cloudflare-tunnel.md) |
| Questions          | [Tagged answers](business/questions.md), text search, open questions, tag suggestions, counts and local REST operations | PostgreSQL and opt-in knowledge scopes on MCP                                                          |
| Activity           | Local history, filters and linked additions via UI, REST or MCP                                                         | PostgreSQL and relevant scopes for Bearer clients                                                      |
| Database           | Fresh format 2 data, manual export and isolated restore                                                                 | Private peer-authenticated socket and a compatible dump                                                |

The web interface and REST endpoints stay on the local computer. The application has no local password, passphrase, second factor, Notes module or local task replica. iCloud password access and encrypted OneDrive backup transfer are retired. See [verification](verification.md) and [remaining checks](future/README.md).
