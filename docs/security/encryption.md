# Encryption

The questions, answers and messages of each person are encrypted in the database with a key that belongs to that person alone. A copy of the database, an export or an admin page shows none of them. The running app opens them to answer the person and the assistants they approved, so nothing changes for either.

## Create or change your key

1. Open **Settings → Encryption**.
2. Choose **Create key** or **Change key** and confirm. It usually takes a few seconds. Your pages and assistants wait until it ends.

- A new account starts with a key. An account from before this protection has none, and every page shows a notice that leads to **Settings → Encryption**. Creating the key encrypts what is already there.
- DayByDay makes the key at random and never shows it, so there is nothing to type, remember or lose.
- A change opens everything with the key you have, encrypts it with a new one and deletes the old one, all in one transaction. If it fails, the key and every record stay as they were.
- You can do it once a month (`key_change_too_soon`). The key that came with a new account does not count.
- Only you can do it, in your own browser session. Assistants and admins cannot.

## What is encrypted

| Data                                                                                                                                                                                                                                                                                     | In the database or the store                                      |
| ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------------- |
| Questions and answers, with every step of their history                                                                                                                                                                                                                                  | Encrypted with the person's key                                   |
| The detail and the old and new text of every activity entry, also those of tasks and events                                                                                                                                                                                              | Encrypted with the person's key                                   |
| [Messages](../integrations/messages.md) by text and email: the text, the subject, the names, numbers and addresses of the people, the names of files, the title of what they are about, a task, event or change that one suggests, the phone of the person, and the note about a consent | Encrypted with the person's key                                   |
| The files of an email that waits to be sent                                                                                                                                                                                                                                              | Encrypted, with a random key of their own                         |
| Saved backups                                                                                                                                                                                                                                                                            | Encrypted, each file with a random key of its own                 |
| Access to connected accounts                                                                                                                                                                                                                                                             | Encrypted with the [installation key](#keep-the-installation-key) |
| A text that arrived, for the seconds until it is read                                                                                                                                                                                                                                    | Encrypted with the installation key                               |
| Which phone or address a message, a consent or an opt-out belongs to                                                                                                                                                                                                                     | A keyed digest of it, made with the installation key              |
| Tags, dates, sources, the names of assistants, the target and result of an activity entry, and the size of a text                                                                                                                                                                        | Plain                                                             |
| When a message was sent, its state, cost and kind, what came of it, the IDs of its tasks and events, its ID in the mailbox and whether it is read or starred there, the address of the mailbox and the service numbers                                                                   | Plain                                                             |
| Tasks, events, checklists and their history, attachments, the choices for messages and the rules for assistants                                                                                                                                                                          | Plain                                                             |

A backup that a person downloads is plain, so that it can be restored anywhere. Creating a key also does not reach older copies. Delete the exports and downloads from before that you no longer need. PostgreSQL keeps the earlier text in its own files until it uses that space again.

## Who can read them

The person, and the assistants they approved. No page, route or tool gives them to anybody else, whatever the role.

This is not end-to-end encryption. DayByDay searches, compares and answers over MCP on the server, so the running app can open the text. Whoever controls that computer, or has both a copy of the database and the installation key, can do the same. Do not promise more than this to the people who sign in, and keep passwords and codes out of answers.

## Keep the installation key

`app/vault-key` (`ENV_VAULT_KEY`) encrypts the key of every person, the key of every saved backup and the access to connected accounts. The installer creates it once. It is not in the database or in an export.

- **Copy it to another place than your exports**, such as a password manager. An export and this key together open everything. An export without it opens none of what is encrypted.
- **If DayByDay runs with another key or none**, questions, answers, messages, activity and backups answer `encryption_unavailable` (503), assistants are refused, no message is sent, no mailbox is read and nobody new can join. Tasks and events keep working in the browser. Put the right file back and run `./daybyday up`. Nothing is lost while you can do that, so never clear a stored key in the database to get past the error.
- **If it is lost for good**, nobody can open what it protects. Follow [the recovery steps](../operations/recovery.md#if-the-installation-key-is-lost). A downloaded backup is the only copy that needs no key, so download one from time to time.
- **If it leaked**, follow the [response steps](README.md#respond-to-exposure).

## How it works

```text
installation key (on the host only)
├── key of each person (random, stored encrypted in security.users)
│   ├── AES-256-GCM: questions, answers, history, activity and messages
│   └── HMAC-SHA-256: a digest that finds a question that is already there
├── key of each saved backup (random, stored encrypted in the file)
├── HMAC-SHA-256: a digest that finds a phone number or an address, with a key for each purpose
└── access to connected accounts
```

- Every text has a random nonce and is bound to its person, its row and its field. One that was changed, moved or replaced by a plain text is refused.
- A person without a key has only plain rows, and a person with one only encrypted rows. The key and the rows change in one transaction while the person's work is paused, as for a restore, so no row needs a mark.
- The database cannot read the text. A search, an A–Z order and a text filter of the activity open the rows of that person in memory. Everything else stays in SQL. The [verification record](../verification.md#encryption) has the times.
- The digest ignores case, accents and repeated spaces. Only the person's key makes it, so a copy of the database confirms no guess about a question. Without a key there is none, and a new question is compared with every other one of that person.
- After a new key, a retry with an `idempotencyKey` from before it is refused and nothing is written twice.
- Messages need a key, so none of them is ever plain. A person without one cannot save, read or send any, and their mailbox is not read. The digest of a phone or an address comes from the installation key, because an opt-out has to count for everybody who uses the same messaging service. A copy of the database does not reveal it, and with the installation key somebody could test guesses.
- The files of an email that waits are sealed with a key of their own, which the row of that email holds encrypted. So a new key of the person changes the row and not the file.

The design follows the [OWASP guidance](https://cheatsheetseries.owasp.org/cheatsheets/Cryptographic_Storage_Cheat_Sheet.html) on storing data and keys apart, [envelope encryption](https://docs.cloud.google.com/kms/docs/envelope-encryption) and [blind indexes](https://ciphersweet.paragonie.com/internals/blind-index).

## Protect another text

1. Read and write the column only through a cipher of its module, like [QuestionCipher](../../dotnet/DayByDay.Memory.Common.Persistence/Encryption/QuestionCipher.cs) or [ActivityCipher](../../dotnet/DayByDay.Security.Common.Persistence/Activity/ActivityCipher.cs), with the key from [IUserKeys](../../dotnet/DayByDay.Security.Common.Domain/IUserKeys.cs). Never filter or sort by it in SQL.
2. Add it to the [IUserDataSealer](../../dotnet/DayByDay.Security.Common.Domain/IUserDataSealer.cs) of the module, which every new key runs, and let `dayapp` update the column in [permissions.sql](../../devops/local/docker/permissions.sql).
3. Open it when a backup is made and encrypt it when one is restored.
4. Change what people are told: **Settings → Encryption**, the [privacy statement](privacy.md) and the table above.
