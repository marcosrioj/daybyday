# Backup and recovery

| Kind                                       | Who          | Contains                                             |
| ------------------------------------------ | ------------ | ---------------------------------------------------- |
| [Backup in Settings](#backups-in-settings) | Each person  | Their own questions, planning, activity and settings |
| [Database export](#export-the-database)    | The operator | Everything of everybody                              |

Keep the files private. A downloaded backup is not encrypted. In an export, the questions, answers, activity texts, messages and saved backups are [encrypted](../security/encryption.md) and the rest is not.

## Backups in Settings

Open **Settings → Backups** and choose **Create backup**, then **Download**. The file holds questions, tasks, events, lists, checklists, attachments, their history, the activity log, the [choices for messages](../integrations/messages.md#choose-for-everything-a-channel-or-an-account) including the [time for unlinked messages](../integrations/messages.md#unlinked-messages), and the rules for assistants. It holds no password, token, connected account, assistant connection with its answer about the central memory, or variable. It also holds no message, conversation, person, phone, consent or permission for OpenAI. It carries no user ID and no key, so another person can restore it into their own account, on any installation. DayByDay encrypts the copy that it keeps, not the file that you download.

To restore:

1. Choose a backup in the list, or upload a `.daybyday.json` file that you trust. DayByDay checks the format, checksum and relations before it saves the file.
2. Choose **Restore**, review the date and counts, and type `RESTORE`. This replaces your records. Nobody else is affected.
3. DayByDay first saves a **Safety copy** of the current records. If you are at your backup limit, your oldest other backup is deleted to make room, and the dialog says so.
4. Check the records. To go back, restore the safety copy.

- The records are replaced in one transaction. If it fails, nothing changes. The settings are written separately, so check **Settings → Messages** and **Settings → MCP access** after an error.
- A backup from before the rules for assistants leaves the current rules as they are. One from before Messages has the choices for sorting email, and they come back as the choices of today.
- A restored retention period applies to messages already saved. A restored AI choice does nothing until you allow OpenAI for that account again, unless what you allowed there already covers it.
- `backup_busy` means that your own requests, sync run or another restore are still finishing. Try again.
- After a restore, sync reads the provider again before it sends anything, and connections stay as they were. Reminders by text and email are planned again from the restored records.
- A file holds up to 32 MiB. Use the database export for more.

## Export the database

```sh
./daybyday backup
```

This writes two files to `ENV_HOME/exports` with the services running: `daybyday-<time>.dump` (PostgreSQL) and `daybyday-<time>.store.tar` (attachments, backups and the files of email that waits). Copy the pair to a private place, and `app/vault-key` to [another one](../security/encryption.md#keep-the-installation-key). Without that key nobody can open the questions, answers, activity, messages and saved backups of the export, and each person connects their accounts again. Nothing deletes old exports.

## Restore an export

Restore only an export you trust, into a new folder. The command never touches an existing installation.

```sh
./daybyday build
export ENV_HOME="$HOME/.local/share/daybyday-restored"
./daybyday restore --dump "$HOME/private-backups/daybyday-20261221-103000.dump" \
  --store "$HOME/private-backups/daybyday-20261221-103000.store.tar"
```

1. Stop the original installation from a shell that has its own `ENV_HOME` (`./daybyday down`), because both use port 7443.
2. Replace `app/vault-key` in the new folder with the saved one (mode `0600`) before the first `up`. If you forget it, questions and answers return `encryption_unavailable`. Replace the file then and run `up` again.
3. Run the `configure` commands of [setup](../setup.md#3-install-and-start), also the one for [Twilio](../setup.md#8-send-text-messages-optional) if you use it, then `./daybyday up`.
4. Trust the new certificate, sign in and check the records.
5. Nothing is sent, neither text messages nor email, until an admin [lets this installation send](sms.md#after-a-restore). Do it only when the original no longer runs.

Rehearse this from time to time. An export that was never restored is not a proven backup. The [Compose drill](../quality/local-verification.md#drills) does it with synthetic data.

## If the installation key is lost

First look for `app/vault-key` in every copy of the folder of that installation, also one that setup renamed to `<folder>.previous-<project>`. Without it nobody can open the questions, answers, activity, messages and saved backups, and no tool brings them back. Tasks, events and files stay readable.

1. Write down or copy what you still need from the tasks and events.
2. Run `./setup.sh --recreate`. It starts an empty installation with a new key and keeps the old one offline.
3. Each person signs in, uploads the last backup they downloaded and restores it. They connect their accounts and assistants again.

## Go back to an earlier revision

Export before each update. To go back, check out the earlier revision and restore that export into a new folder with it. Never start an earlier revision on a database that a later one has migrated. For a revision from before Messages, read [what else to look at](update-to-messages.md#go-back).
