# Security

One installation holds many private workspaces. This guide says who can do what, how workspaces stay apart and what to do when something leaks. The [privacy statement](privacy.md) says the same to the people who use it.

## Accounts and roles

| Role    | Can do                                                                                                         |
| ------- | -------------------------------------------------------------------------------------------------------------- |
| `user`  | Everything that is not administrative: planning, integrations, mail, assistants, backups, removing the account |
| `admin` | The same, plus [Admin](../operations/admin.md): people, variables, storage and the OpenAI status               |

- Anyone who signs in with a verified email gets an account while sign-up is open. Every new account is a `user`.
- An account is known by the provider and the stable ID that the provider gives, never by its email. An address that already has an account through another provider is refused.
- The role is read on every request, so a change applies to the next one. An admin gets no way to read other people's content in the app, in the API or over MCP.
- Anyone can remove their own account under **Settings → Privacy**. This deletes their records, files, access tokens and connections. The last admin has to give the role to someone else first.

## How workspaces stay apart

- Every row of user data has a `user_id`. EF Core applies a filter for the current user to every query, and a write stamps it. Object keys start with the user's ID, and the server builds them.
- The current user comes from the browser session, the MCP address with its token, or the owner of a notification's mailbox or channel. A request never names a user in its content, except in the admin routes about people.
- An MCP token works only at the address of the person who approved it.
- Limits, sync runs, backups and restores work for one person at a time and never hold back another.

## Boundaries

| Boundary                     | Protection                                                                                                                                                                                                                                                    |
| ---------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Sign-in and consent          | One-use state bound to the browser, PKCE, nonce, exact callback and five minutes. The provider's signature, issuer, audience and email are checked.                                                                                                           |
| Browser requests             | HTTPS, exact host, same origin, an anti-forgery token on writes, and a Secure, HttpOnly session cookie that lasts up to 30 days                                                                                                                               |
| Computer                     | Only `127.0.0.1:7443` is published. PostgreSQL and the store are on internal networks without a route out.                                                                                                                                                    |
| Tunnel                       | Only the connector may reach the private port. The browser hostname serves the web app. The MCP hostname serves MCP, OAuth and notifications.                                                                                                                 |
| Notifications                | Mail notifications need a token signed by Google for the saved service account. Calendar notifications need a secret stored as a hash.                                                                                                                        |
| Database                     | The app signs in as `dayapp`, which cannot change the schema or immutable columns. Migrations use another role.                                                                                                                                               |
| Access to connected accounts | Encrypted with `ENV_VAULT_KEY`, bound to the user and provider. The key is not in the database.                                                                                                                                                               |
| Rate limits, for each minute | 600 browser requests for each person, 30 sign-in attempts for each address, 60 MCP requests for each person                                                                                                                                                   |
| Content                      | Tasks, events, email, answers and files are untrusted text. The app renders them safely, and assistants are told to ignore commands in them. The only text they are told to follow is the rules that the person writes in Settings, which no tool can change. |

## Known risks

- **The operator can read everything.** Whoever controls the computer, Docker or the database can read records, exports and backups, and can use the vault key. Encrypting access tokens protects a copied database, not a hostile administrator.
- **An assistant can misuse what it is allowed to do.** It can leak what it reads or follow a command hidden in an email. Give each one the fewest permissions. Sending and deleting email is one permission, `mail:send`, which the approval page never selects by itself. Be careful with it and `mail:read` together.
- **A shared memory shares mistakes.** What one assistant saves in the questions and answers reaches the others. Each answer shows who changed it last, and its **Activity** shows every version.
- **Sorting sends email text to OpenAI** and can be tricked into a wrong record. It never sends mail and never acts on a link.
- **Cloudflare ends the public TLS connection** and could read that traffic.
- **Open sign-up invites strangers.** Set `ENV_SIGNUP`, `ENV_MAX_USERS`, `ENV_SIGNUPS_PER_HOUR` and the per-person limits before publishing the address. There is no limit on the total size of attachments.
- **Database exports and downloaded backups are plain files.**

## Respond to exposure

1. If the computer may be compromised, run `./daybyday down` and disconnect it from the network.
2. **A person's account or device.** Block the account under **Admin → People**, which ends its sessions, assistants and sync. The person revokes DayByDay at the provider, for example in [Google Account connections](https://myaccount.google.com/connections).
3. **An assistant.** Disconnect it under **Settings → MCP access** and review the activity and history.
4. **The Google client.** Create a new secret in Google Cloud, then run `./daybyday google configure` and `up`.
5. **The OpenAI key.** Revoke it at OpenAI first, then run `./daybyday openai configure` and `up`.
6. **The vault key.** Stop the installation, delete `app/vault-key` and run `./daybyday up`. A new key is created, and everyone connects their accounts again. They should also revoke the old access at the provider.
7. **The tunnel token.** Rotate it in Cloudflare and configure the tunnel again.

Revoking access does not undo what was already done at a provider or recover what a client copied.
