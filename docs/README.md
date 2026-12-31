# Documentation

Start with [setup](setup.md) to run DayByDay and with [AGENTS.md](../AGENTS.md) to change it. Each subject has one guide.

| Use DayByDay                                       | Contents                                                                                                                  |
| -------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------- |
| [Set up from zero](setup.md)                       | The only configuration guide: host, Google, OpenAI, tunnel, first admin, Twilio                                           |
| [Daily use](business/README.md)                    | Tasks, events, questions, messages, activity and undo                                                                     |
| [Integrations](integrations/README.md)             | Providers, two-way sync, conflicts, and how to add a provider                                                             |
| [Messages](integrations/messages.md)               | Saved email and texts, replies, OpenAI, [reprocessing](integrations/messages.md#reprocess-messages), states and providers |
| [Email](integrations/email.md)                     | What a mailbox adds: arrival, automatic mail, files, drafts, reminders and organizing                                     |
| [Text messages](integrations/sms.md)               | What a phone adds: answers by text, texts from anybody, consent, costs and the rules                                      |
| [MCP](integrations/mcp.md)                         | Connect an assistant, central memory, permissions, tools and OAuth                                                        |
| [OpenAI](integrations/openai.md)                   | The one Platform key that understands messages, its limits and what it gets                                               |
| [Privacy statement and terms](security/privacy.md) | What is kept, what leaves, how to delete it and the terms of service                                                      |

| Operate DayByDay                                       | Contents                                                                                |
| ------------------------------------------------------ | --------------------------------------------------------------------------------------- |
| [Commands](operations/README.md)                       | Daily commands, updates and incidents                                                   |
| [Admin](operations/admin.md)                           | Overview, people, variables, file cleanup, OpenAI and SMS                               |
| [Run text messages](operations/sms.md)                 | Readiness, stages, costs, stopping, numbers and the pilot                               |
| [Update to Messages](operations/update-to-messages.md) | For an installation with **Settings → Mail**: what moves, what to check, how to go back |
| [Backup and recovery](operations/recovery.md)          | Backups in Settings, database exports and restores                                      |
| [Security](security/README.md)                         | Accounts, roles, boundaries, threats and response                                       |
| [Encryption](security/encryption.md)                   | The key of each person, and what it protects                                            |

| Change DayByDay                                     | Contents                                                  |
| --------------------------------------------------- | --------------------------------------------------------- |
| [Execution guide](execution-guide.md)               | Which guide to read, how to work and local commands       |
| [Architecture](architecture/README.md)              | Decisions, data ownership and the path to several servers |
| [Backend](backend/README.md)                        | HTTP routes, response rules and background work           |
| [Backend conventions](backend/patterns.md)          | Where logic lives, projects and how to add an operation   |
| [Migrations](backend/tools/migration-tool.md)       | Schemas, the EF tool and grants                           |
| [Object storage](backend/object-storage.md)         | Attachments, backups and waiting files in S3              |
| [Web app](frontend/README.md)                       | Structure, interface rules, routes and contract updates   |
| [Local verification](quality/local-verification.md) | Tests, drills, formatting and scans                       |
| [Verification record](verification.md)              | What was checked, and what was not                        |
| [Remaining work](future/README.md)                  | Open checks and known limits                              |
