# Exports, recreation and rollback

## Choose a backup

| Goal                                                                                    | Create                                                                             | Restore                                                                                      |
| --------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------- |
| Save or transfer DayByDay records                                                       | [Settings → Backups](../frontend/README.md#backups) saves a `.daybyday.json` file. | Review the selected copy in Settings and confirm replacement of local records.               |
| Preserve the full PostgreSQL database before a release or recover a failed installation | [`./daybyday backup`](#export-a-current-database) creates a `.dump` file.          | Use the [isolated CLI procedure](#isolated-restore-drill) with a new installation directory. |

Both formats contain private plaintext. Keep a copy on a separate private device. Activity can include edited or removed Google task and calendar fields and deleted answers. Neither format includes live Google records, Google credentials, ChatGPT sign-in tokens, the OpenAI Platform key, the MCP key and its permissions, the Gmail watch cursor and reviewed message IDs, the tunnel token, browser preferences such as theme and page sizes, or local certificates. Only Settings backups include the [mail and OpenAI settings](#settings-in-a-backup). A restore cannot reverse actions at Google. Downloading an existing Settings backup does not refresh its contents.

## Restore from Settings

Use the [installed workspace](https://localhost:7443/) with Docker running. The Vite demo has no database. Open **Settings → Backups**. Choose **Create backup**, then **Download** on the new row. This saves versioned questions and answers, tags, their order on each question, the activity log with linked details and the [mail and OpenAI settings](#settings-in-a-backup). The activity log includes every source: web, local API, MCP and Gmail sorting. The database schema, grants and migration history stay with the installation.

New manual backups and safety copies use archive version 3. You can still upload, download and restore version 1 and 2 copies. DayByDay preserves the original file and checksum, including data from retired features. Restoring an older copy uses only questions, answers, tags, links and activity, and keeps the current settings. The restore dialog shows **Settings: Not included** for these copies. Keep older files private. To transfer just the current records, create a new backup after verifying the restore.

1. Choose an existing row or use **Upload backup** to import a trusted `.daybyday.json` file from another installation. DayByDay verifies the file format, version, checksum, fields and relationships before saving it. Uploading creates a separate copy and leaves the current records intact. PostgreSQL archives and SQL scripts require separate tools.
2. Finish edits and stop automated clients temporarily. Select **Restore**, check the original date, record counts and settings, type `RESTORE` and choose **Restore database**. This replaces the full local collection, including the activity log, and the saved settings. It does not merge changes.
3. DayByDay validates the saved file again. It creates a **Safety copy** of the current records and settings before replacing the records in one database transaction. A failed safety copy prevents replacement. The settings are applied last, before the transaction commits. If a write fails, PostgreSQL rolls back the transaction and DayByDay puts the previous settings back. A completed safety copy remains in the list even if restoration failed.
4. Refresh other open tabs and check **Questions**, **Activity**, **Settings → Mail** and **Settings → OpenAI**. Confirm the expected answers, tags, recent interactions and settings.
5. To undo a restore, check the date of the **Safety copy** taken immediately before it and restore that entry. This creates a new safety copy of the current data. Restart MCP clients after reviewing the restored records and their access.

### Settings in a backup

Version 3 adds the settings that DayByDay itself keeps outside the database, without any credential.

| Area                  | Saved and restored                                                                                                           |
| --------------------- | ---------------------------------------------------------------------------------------------------------------------------- |
| **Settings → Mail**   | Pub/Sub topic, subscription and service account, whether new mail becomes tasks and events, the task list and the time zone. |
| **Settings → OpenAI** | The connection in use, and the model and reasoning level chosen for the ChatGPT plan and for the OpenAI Platform.            |

Restoring writes only the settings that differ. Each feature checks them as Settings would, so an unknown time zone or a malformed name stops the restore before anything changes. A restored model applies once its connection works. On a new installation, sign in with Google, ChatGPT or a Platform key as usual. Restored mail settings do not start notifications. Choose **Start notifications** in **Settings → Mail** to watch the inbox again. If the current settings cannot be read, a restore still runs, and its safety copy holds no settings.

The MCP key and its permissions are credentials and stay out of every backup. Generate a new key after restoring on another computer. Browser preferences such as the theme and page sizes stay in each browser.

### Storage and troubleshooting

- Settings accepts up to **32 MiB per file** and stores up to **100 copies**, including uploads and safety copies. Both the selected file and the current data must fit to restore. For a larger database, use the command-line export and isolated restore.
- The app stores each backup in its own directory under `DAY_HOME/backups`. The default location is `$HOME/.local/share/daybyday/backups`. Directories use mode `0700` and files use `0600`. The file `backup.daybyday.json` contains the data. Its companion `summary.json` holds the list metadata and file digest. Keep both together.
- There is no automatic cleanup. Keep at least one free slot for a safety copy and an extra slot if uploading. If full, download copies you need, stop the project with `./daybyday down`, move complete older backup directories to private storage outside the installation, then run `./daybyday up`. Preserve the data files unchanged.
- If DayByDay is busy, let pending calls finish before trying again. If the browser loses the response, refresh the list and inspect the current records before retrying. A safety copy alone cannot confirm a successful restore.
- If storage is unavailable, check free space, ownership and permissions. A damaged file or an unsupported format needs a different trusted copy. Never edit checksums to force a restore.

## Start a new database

For a previous release that used a passphrase, first use that release's backup and verification procedure. Save access to the earlier checkout, configuration, database and any recovery material. Starting over **does not import** earlier local records, credentials or MCP keys. Google Tasks and Google Calendar remain with Google.

```sh
./setup.sh --recreate
```

Enter the Google owner address, review the prompt and type `RECREATE` only when you intend to start fresh. The installer stages a private configuration and builds both images before stopping services. It renames the old configuration to a sibling folder with suffix `.previous-<old-project>`, keeps the old PostgreSQL volume offline and creates a new Compose project. Only the local HTTPS files and a configured Docker connector carry over. Settings backups stay in the archived installation directory. Download any required copies before recreation. **No MCP key is issued automatically.** Open local Settings to reconnect Google and enable the needed MCP scopes.

After a normal installation, use `./setup.sh` without recreation for subsequent updates. A missing volume can mean the wrong Docker context. Check `docker context show` and the original installation location before continuing. Never run `docker volume prune` during recovery.

## Export a current database

Run `./daybyday backup` with PostgreSQL running. The CLI streams a custom PostgreSQL dump to a private temporary file, checks its catalogue with `pg_restore --list` and publishes it under `DAY_HOME/exports`. The default home is `$HOME/.local/share/daybyday`. The export includes the Security and Knowledge schemas, migration histories, questions, answers, tags and activity. It also retains any [inactive schema from an earlier release](../backend/tools/migration-tool.md#upgrade-and-recovery-guarantees). The export excludes live Google records and grants, the MCP key, local HTTPS material, the tunnel token and the mail and OpenAI settings, which live in private files rather than the database. Use a Settings backup to keep those settings. Restoring a format 2 export from before Questions were introduced creates an empty Knowledge schema. Exports with the earlier tag arrays [upgrade automatically](../backend/tools/migration-tool.md#convert-existing-question-tags).

**These exports are plaintext and manual.** Keep copies on a private, access-controlled device, set files to 0600 and folders to 0700, and exclude them from sync. There is no automatic retention. The application does not encrypt or transfer exports to OneDrive. A catalogue check alone cannot prove that a dump can be restored.

## Isolated restore drill

Only restore a trusted dump from this database format. PostgreSQL archives can execute database commands. Use a new path, a private copy of the export and the appropriate Google account address. Replace the sample filename and address.

```sh
./daybyday build
export DAY_HOME="$HOME/.local/share/daybyday-restored"
./daybyday restore --dump "$HOME/private-backups/daybyday-20261201-103000.dump" --owner owner@gmail.com
./daybyday status
```

The restore command refuses an existing destination. It initializes a separate project, restores in a single transaction, applies the restricted EF migration and grants, stops the database and prints the new local CA fingerprint. No app, credentials or connector are activated. For a synthetic rehearsal use [the local drill](../execution-guide.md#disposable-compose-drill).

Before using the restored installation, stop the original project from a shell with the original `DAY_HOME`. In the new shell run `./daybyday up`, [trust its CA](README.md#trust-https) and check **Questions** and **Activity** locally before connecting Google. Generate a new MCP key only when needed. Set the chosen `DAY_HOME` in future shells. To switch back, run `./daybyday down` in the restored shell before restarting the original project.

## Return to the previous release

Stop the upgraded services and use the checkout and build that created the pre-upgrade export to [restore it separately](#isolated-restore-drill). For example, use `92c1e8b` for an export from that array-based Questions release. Changes since that export will be absent. Do not run earlier binaries on the upgraded volume.

For rollback after a full recreation, stop the new project first. Preserve its directory under a different name. Return the archived configuration to its original path, including its original project name. Use the matching earlier checkout, tools and images to start the previous database. The earlier release may require its original credentials. Never attach the new application to the old volume or import old dumps into the new schema. After rollback, check whether external services still reflect actions taken by the newer release. An offline volume and its matching configuration are sensitive. Keep them private until you have confirmed which installation to retain.
