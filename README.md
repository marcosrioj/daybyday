# DayByDay

DayByDay is a self-hosted planner for tasks, events, questions and the assistants that help with them. Everyone signs in with their own account and gets their own private workspace. Records live in DayByDay's PostgreSQL database. Connected accounts, such as Google, are copied both ways in the background. Assistants work with the same records over [MCP](docs/integrations/mcp.md). [Messages](docs/integrations/messages.md) brings their email and, where an admin turns it on, their text messages together with the tasks and events they are about.

- **Everyone** has the same features: planning, integrations, messages, assistants and backups.
- **Admins** also manage people, limits, variables, storage and the numbers for text messages. Admin is a role, and any number of people can hold it.
- **Questions, answers and messages** are [encrypted](docs/security/encryption.md) in the database with a key for each person. Neither a copy of the database nor an admin page shows them.

## Start

1. [Set up an environment from zero](docs/setup.md). It is the only configuration guide.
2. Open [https://localhost:7443/](https://localhost:7443/) and sign in.
3. Connect an account under **Settings → Integrations**.

| Command                       | Purpose                                  |
| ----------------------------- | ---------------------------------------- |
| `./setup.sh`                  | Install, or update to this checkout      |
| `./daybyday up` and `down`    | Start and stop                           |
| `./daybyday status`, `doctor` | Check the services and HTTPS             |
| `./daybyday backup`           | Export the database and the stored files |

## Develop

Start with [AGENTS.md](AGENTS.md). Use the [documentation index](docs/README.md) to find a specific topic. Builds, tests and security checks run locally with synthetic data.
