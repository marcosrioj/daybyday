# Security

One installation holds many private workspaces. This guide says who can do what, how workspaces stay apart and what to do when something leaks. [Encryption](encryption.md) says how questions and answers are kept, and the [privacy statement](privacy.md) says the same to the people who use DayByDay.

## Accounts and roles

| Role    | Can do                                                                                                                          |
| ------- | ------------------------------------------------------------------------------------------------------------------------------- |
| `user`  | Everything that is not administrative: planning, integrations, mail, assistants, backups, removing the account                  |
| `admin` | The same, plus [Admin](../operations/admin.md): people, variables, storage, the OpenAI status and the numbers for text messages |

- Anyone who signs in with a verified email gets an account while sign-up is open. Every new account is a `user`.
- An account is known by the provider and the stable ID that the provider gives, never by its email. An address that already has an account through another provider is refused.
- The role is read on every request, so a change applies to the next one. An admin gets no way to read other people's content in the app, in the API or over MCP.
- Anyone can remove their own account under **Settings → Privacy**. This deletes their records, files, access tokens and connections. The last admin has to give the role to someone else first.

## How workspaces stay apart

- Every row of user data has a `user_id`. EF Core applies a filter for the current user to every query, and a write stamps it. Object keys start with the user's ID, and the server builds them.
- The current user comes from the browser session, the MCP address with its token, the owner of a notification's mailbox or channel, or the person who has the service number that a text was sent to. A request never names a user in its content, except in the admin routes about people and service numbers.
- An MCP token works only at the address of the person who approved it.
- Limits, sync runs, backups and restores work for one person at a time and never hold back another.

## Boundaries

| Boundary                             | Protection                                                                                                                                                                                                                                                                                                                                                                     |
| ------------------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| Sign-in and consent                  | One-use state bound to the browser, PKCE, nonce, exact callback and five minutes. The provider's signature, issuer, audience and email are checked.                                                                                                                                                                                                                            |
| Browser requests                     | HTTPS, exact host, same origin, an anti-forgery token on writes, and a Secure, HttpOnly session cookie that lasts up to 30 days                                                                                                                                                                                                                                                |
| Computer                             | Only `127.0.0.1:7443` is published. PostgreSQL and the store are on internal networks without a route out.                                                                                                                                                                                                                                                                     |
| Tunnel                               | Only the connector may reach the private port. The browser hostname serves the web app. The MCP hostname serves MCP, OAuth, notifications and the two routes for text messages.                                                                                                                                                                                                |
| Notifications                        | Mail notifications need a token signed by Google for the saved service account. Calendar notifications need a secret stored as a hash. Text messages and their reports need Twilio's signature over the exact public address and every field, for the saved account, number and messaging service.                                                                             |
| Database                             | The app signs in as `dayapp`, which cannot change the schema or immutable columns. Migrations use another role.                                                                                                                                                                                                                                                                |
| Questions, answers and text messages | [Encrypted](encryption.md) with a key for each person, like the texts of the activity. The database holds these keys only encrypted.                                                                                                                                                                                                                                           |
| Access to connected accounts         | Encrypted with `ENV_VAULT_KEY`, bound to the user and provider. The key is not in the database. It also encrypts the key of each person and the saved backups.                                                                                                                                                                                                                 |
| Rate limits, for each minute         | 600 browser requests for each person, 30 sign-in attempts for each address, 60 MCP requests for each person, 600 requests from the provider of text messages for each address                                                                                                                                                                                                  |
| Answers by text                      | They count only from the phone and to the number of the message that they answer, and only when it is certain [which one that is](../integrations/sms.md#answer-by-text). They can complete a simple task, repeat a reminder, confirm for the person who writes, or reach a person who waits. What allows a message, opt-outs and limits are read again just before each send. |
| Texts from anybody                   | They can [only show](../integrations/sms.md#texts-from-anybody), up to a limit for each day, and never ring the person's phone. A blocked sender leaves nothing. With OpenAI turned on for that, a text can add one task or event, and a change waits for the person. A code to sign in reaches neither OpenAI nor an assistant.                                               |
| Content                              | Tasks, events, email, texts, answers and files are untrusted text. The app renders them safely, and assistants are told to ignore commands in them. The only text they are told to follow is the rules that the person writes in Settings, which no tool can change.                                                                                                           |

## Known risks

- **The operator can reach everything.** Whoever reads the database or an export sees tasks and events, and no question or answer. Whoever controls the computer also has the installation key and the running app, and [could open them](encryption.md#who-can-read-them). Encryption protects against a copied database and a look into the tables, not against a hostile administrator of the computer.
- **An assistant can misuse what it is allowed to do.** It can leak what it reads or follow a command hidden in an email. Give each one the fewest permissions. Sending and deleting email is one permission, `mail:send`, which the approval page never selects by itself. Be careful with it and `mail:read` together. With `sms:write` and `sms:send` an assistant can text any Canadian mobile number in the name of a person who took the [responsibility](../integrations/sms.md#on-your-own-responsibility) for that. It has to show the text first, but nothing can prove that it did. The approval page selects neither by itself, and every message shows under **Messages** with the name of the assistant.
- **A shared memory shares mistakes.** What one assistant saves in the questions and answers reaches the others. Each answer shows who changed it last, and its **Activity** shows every version.
- **A text message is not private.** Twilio and the carriers can read it, and whoever holds the phone, or takes over its number, can answer as its owner. Reminders name no title unless the person allows it, and DayByDay never asks for a password by text. **The sender of a text can be forged, and no message carries a code that proves an answer.** Somebody who does that could complete a simple task, repeat a reminder, confirm an appointment or answer a person who waits. They could read nothing, move no date and write to nobody else. Every answer shows under **Messages**, and everything else needs a sign-in.
- **Sorting sends email text to OpenAI** and can be tricked into a wrong record. It never sends mail and never acts on a link.
- **Reading replies sends texts to OpenAI** and can be tricked into a wrong choice. A person can change with their words to which conversation with you they belong and, because the last messages go along, perhaps to whom your next answer goes. OpenAI chooses only among people you texted, a person gets only words that you wrote, and your phone says who got them.
- **Adding tasks and events from texts sends them to OpenAI too,** and anybody who knows the service number can write one. A stranger could put a wrong task or event into the planner, up to 20 in a day for each number and 200 in all, or a wrong suggestion. Each one says which text it came from and can be undone. Such a text changes, deletes and completes nothing, copies no link and sends nothing.
- **Cloudflare ends the public TLS connection** and could read that traffic.
- **Open sign-up invites strangers.** Set `ENV_SIGNUP`, `ENV_MAX_USERS`, `ENV_SIGNUPS_PER_HOUR` and the per-person limits before publishing the address. There is no limit on the total size of attachments.
- **Downloaded backups are plain files.** Tasks, events and attachments in a database export are plain too.

## Respond to exposure

1. If the computer may be compromised, run `./daybyday down` and disconnect it from the network.
2. **A person's account or device.** Block the account under **Admin → People**, which ends its sessions, assistants and sync. The person revokes DayByDay at the provider, for example in [Google Account connections](https://myaccount.google.com/connections).
3. **An assistant.** Disconnect it under **Settings → MCP access** and review the activity and history.
4. **The Google client.** Create a new secret in Google Cloud, then run `./daybyday google configure` and `up`.
5. **The OpenAI key.** Revoke it at OpenAI first, then run `./daybyday openai configure` and `up`.
6. **The installation key.** It opens data only together with a copy of the database, an export or the store. Never delete `app/vault-key` from an installation in use, because nobody could open the questions and answers again. To replace it, everyone downloads a backup, you run `./setup.sh --recreate`, which makes a new key, and everyone signs in, restores their backup and connects their accounts and assistants again. They should also revoke the old access at the provider. A person who changes their own key does not replace this one.
7. **The tunnel token.** Rotate it in Cloudflare and configure the tunnel again.
8. **The Twilio key or auth token.** Choose **Stop every message** under **Admin → SMS**, then [renew both](../operations/sms.md#renew-the-secrets).
9. **A phone that receives texts.** The person replaces or disconnects it under **Settings → Integrations → SMS**, and nothing from it counts afterwards. An admin can suspend their number meanwhile.

Revoking access does not undo what was already done at a provider or recover what a client copied.
