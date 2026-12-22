# Exports, recreation and rollback

## Recover Google sign-in

A revoked or expired integration grant needs only **Sign in with Google** and renewed consent in **Settings → Google**. Signing out or disconnecting leaves the Web client and verified owner binding in place. The installer fixes the permitted Gmail address. An unreadable client or identity record must never be repaired through anonymous setup.

1. On the trusted host, use the original checkout and installation directory. If remote access is suspect, first [disable the browser route](../integrations/cloudflare-tunnel.md#disable-browser-access-only). Stop the services with `./daybyday down`. This briefly interrupts machine access and ends all browser sessions.
2. Preserve the originals privately. Check ownership, permissions and disk space. Directories should be `0700` and files `0600`. Keep `app/owner-email`, `google/.configured`, the entire Google directory and the existing subject binding. Browser setup stores `google-client.json`, `google-owner.json` and the refresh grant under `google/primary/`. Older installations and initial terminal imports use `google/`. Avoid editing JSON or deleting markers to force first use.
3. For a damaged client, obtain a trusted [Google Web client JSON](../integrations/google-calendar.md#create-a-web-client) outside the checkout. Prefer the same client. Register both redirect URIs when a public browser hostname is saved. Replace only the client using the following commands from the repository root.

   ```sh
   ./daybyday google configure --client "$HOME/Downloads/client_secret.json"
   ./daybyday up
   ./daybyday doctor
   ```

4. Sign in on [localhost](https://localhost:7443/) with the original owner. Reconnect planning and optional Gmail or schedules in Settings when required. Verify the account, active watches and [machine routes](../integrations/cloudflare-tunnel.md#give-a-client-access) before resuming remote access. If the wrong client was imported, stop the services and repeat the import with the preserved original Web client download.
5. If the owner file, subject binding, primary directory or legacy grant needed to identify the owner is damaged, keep the service offline. Restore the matching private originals from trusted storage with the same ownership and permissions. Database exports and Settings archives cannot recover credentials. If no trusted copy exists, retain the original installation and use an [isolated restore](#isolated-restore-drill) with the original owner. Reconfigure integrations there before switching over. Never expose an incomplete installation as a new setup.

## Choose a backup

| Goal                                                                                    | Create                                                                                  | Restore                                                                                      |
| --------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------- |
| Save or transfer DayByDay records                                                       | [Settings → Backups](../frontend/README.md#backups) saves a `.daybyday.json` file.      | Review the selected copy in Settings and confirm replacement of local records.               |
| Preserve the full PostgreSQL database before a release or recover a failed installation | [`./daybyday backup`](#export-a-current-database) creates a `.dump` and a `.store.tar`. | Use the [isolated CLI procedure](#isolated-restore-drill) with a new installation directory. |

Both formats contain private plaintext. Keep a copy on a separate private device. Activity can include edited or removed Google task and calendar fields and deleted answers. Neither format includes live Google records, Google credentials, ChatGPT sign-in tokens, the OpenAI Platform key, the MCP key and its permissions, the Gmail watch cursor and reviewed message IDs, the tunnel token, browser preferences such as theme and page sizes, or local certificates. Only Settings backups include the [mail and OpenAI settings](#settings-in-a-backup). A restore cannot reverse actions at Google. Downloading an existing Settings backup does not refresh its contents.

Both formats exclude [in-app notifications](../frontend/README.md#notifications) and their read status. Restoring Activity leaves the current notification list unchanged.

## Restore from Settings

Use the [installed workspace](https://localhost:7443/) with Docker running. The Vite demo has no database. Open **Settings → Backups**. Choose **Create backup**, then **Download** on the new row. This saves versioned questions and answers, question history, tags, their order on each question, the activity log with linked details, tasks, checklist items, events, attachments with their bytes, the history of each task and event, and the [mail and OpenAI settings](#settings-in-a-backup). The activity log includes every source: web, local API, MCP and Gmail sorting. The database schema, grants and migration history stay with the installation.

New manual backups and safety copies use archive version 4. Version 4 adds tasks, events, attachments and record history. Record history older than 180 days is removed by the first save after a restore, so it does not come back from an old archive. A restore replaces those only when the archive carries them, so a version 1 to 3 copy leaves your current tasks and events alone. Attachments count toward the 32 MiB archive limit. Check **Settings** in the restore dialog. **Mail and OpenAI** means the copy includes both sets of preferences. **Not included** means it restores only records and leaves the current settings alone. This applies to versions 1 and 2 and to version 3 and 4 safety copies made when [settings could not be read](#unreadable-settings).

You can still upload, download and restore version 1, 2 and 3 copies. DayByDay preserves the original file and checksum, including data from retired features. Keep these files private. A new backup after a restore contains the supported records and your current settings.

1. Choose an existing row or use **Upload backup** to import a trusted `.daybyday.json` file from another installation. DayByDay verifies the file format, version, checksum, fields and relationships before saving it. Uploading creates a separate copy and leaves the current records intact. PostgreSQL archives and SQL scripts require separate tools.
2. Finish edits and stop your own automated clients temporarily. A restore waits up to 20 seconds for your open requests and your sync run to end and answers `backup_busy` to your new requests until it finishes. It never pauses another user. Select **Restore**, check the original date, record counts and settings, type `RESTORE` and choose **Restore database**. This replaces the full local collection, including the activity log. It also replaces Mail and OpenAI settings if the selected copy includes them.
3. DayByDay validates the saved file again, then saves a **Safety copy** of the current records. It includes settings only if it can read both Mail and OpenAI preferences. A failed safety copy prevents replacement. A member whose archive list is full (10 by default) loses their oldest other archive, never the one being restored and never anyone else's, to make room: the dialog warns about it before you confirm and the success notice names the deleted copy. The owner at the 100-archive limit is not rotated and must free a slot first. A completed copy stays in the list even if the restore fails. DayByDay replaces records in one PostgreSQL transaction and applies settings just before commit. The [settings files have separate recovery limits](#if-a-restore-fails).
4. Refresh other open tabs and check **Questions**, **Activity**, **Settings → Mail** and **Settings → OpenAI**. Confirm the expected answers, tags, recent interactions and settings.
5. To undo a restore, check the date and settings of the **Safety copy** taken immediately before it and restore that entry. This creates a new safety copy of the current data. Restart MCP clients after reviewing the restored records and their access.

### Settings in a backup

Version 3 added the settings that DayByDay itself keeps outside the database, without any credential.

| Area                  | Saved and restored                                                                                                           |
| --------------------- | ---------------------------------------------------------------------------------------------------------------------------- |
| **Settings → Mail**   | Pub/Sub topic, subscription and service account, whether new mail becomes tasks and events, the task list and the time zone. |
| **Settings → OpenAI** | The connection in use, and the model and reasoning level chosen for the ChatGPT plan and for the OpenAI Platform.            |

Restoring writes only settings that differ. Upload checks the archive structure and size limits. During restore, Mail validates the Pub/Sub names, task list ID and time zone locally. A topic path can be up to 302 characters and a subscription path up to 309, including the project. Restoring settings does not start a Gmail watch. On a new installation, reconnect Google, review the task list and Pub/Sub settings, then choose **Start notifications** in **Settings → Mail**.

The [OpenAI restore](../../dotnet/DayByDay.Assistant.Business.OpenAi/Commands/RestoreOpenAiChoice/RestoreOpenAiChoiceCommandHandler.cs) checks the connection name and the syntax of the model and reasoning level offline. A saved model may be unavailable to your current account. Sign in with ChatGPT or add a Platform key if needed. Before enabling mail sorting, open [Settings → OpenAI](../integrations/openai.md#choose-the-connection), choose an available model and reasoning level and save the connection again. This checks the current catalogue. Saving a Platform model also sends a short test request.

The MCP key and its permissions are credentials and stay out of every backup. Generate a new key after restoring on another computer. Browser preferences such as the theme and page sizes stay in each browser.

### Unreadable settings

An installation without saved choices uses the usual defaults. If DayByDay cannot read a saved Mail or OpenAI file, manual backup stops. A restore can still save a **Safety copy** with records only. If the selected archive includes settings, the restore then stops before replacing records or writing settings. A copy marked **Not included** can still restore records. The app cannot reconstruct unreadable credentials or Gmail watch state from an archive.

For `mail_unavailable` or `openai_storage_unavailable`, stop the app with `./daybyday down` and preserve the affected files privately. Check ownership and permissions under `DAY_HOME/google` and `DAY_HOME/openai` (directories `0700`, files `0600`). Keep `gmail.json` intact because it also contains the watch cursor and reviewed message IDs. Never replace a damaged file with an empty one. If access is repaired, run `./daybyday up`, verify both settings panels and create a manual backup before retrying. If files are damaged, retain the original installation and restore a trusted archive on a separate clean installation. Reconnect accounts and review recent Gmail actions before restarting notifications.

### If a restore fails

An uncommitted PostgreSQL transaction rolls back. The settings files live outside it. If applying settings or committing fails, DayByDay tries to restore the previous Mail and OpenAI settings independently and requests cancellation after ten seconds. A file error or process interruption can leave settings partly changed. The request reports the original error. An unsuccessful recovery attempt also writes a warning to the private application log.

Before retrying, refresh the list and check **Questions**, **Activity**, **Settings → Mail** and **Settings → OpenAI**. Keep automated clients paused until you have checked both panels. If only the settings differ, correct them in Settings. Restoring a safety copy replaces the records as well.

### Sync after a restore

An archive never holds Google tokens, the sync queue, cursors or watch secrets. A restore deletes the queue, cursors and watch channels, marks every restored record that has a Google ID `pending_pull` (a record that was in `conflict` becomes `pending_push`) and sets the full-text flag on descriptions longer than 8,192 characters. The next sync reads Google before it pushes anything, and a queued push saved before the restore is never replayed. The old Calendar watch channel stops on its own within seven days. The sync worker pauses only for the user being restored, because both take that user's lease: a run of that user stops at its next step when the restore begins, and the next tick starts it again afterwards. The other users keep syncing.

Measured with synthetic data on 21 December 2026: a task takes about 1.0 KB in the archive, an event 1.1 KB and a history step 3.3 KB, so 32 MiB holds about 33,000 tasks alone, 7,800 tasks with one history step each or 3,000 with three. A 28.9 MiB archive of 6,981 tasks with steps encoded in 0.6 s, decoded and validated in 1.0 s and reached a working set of 428 MiB. The archive stays version 4 JSON with the 32 MiB limit: the whole archive is decoded in memory at about 15 times its size, so compressing it would only move the limit to the memory cap. Streaming decode is the real fix and waits for a collection that reaches the limit. The 180-day history limit bounds the largest part.

### OAuth connections and restores

OAuth clients, grants, codes, tokens and the audit log are never in a Settings archive, and a restore leaves them alone. A connected assistant keeps working after a restore, and **Settings → MCP access** still lists it. Disconnect an assistant after restoring a copy you do not trust. Starting from a new database drops all connections, so every assistant approves again.

### Storage and troubleshooting

- Settings accepts up to **32 MiB per file** and stores up to **100 copies**, including uploads and safety copies. Both the selected file and the current data must fit to restore. For a larger database, use the command-line export and isolated restore.
- The app stores each backup as two objects in the [object store](../backend/object-storage.md#what-is-stored), under `backups/<user>/<archive>/`. `backup.daybyday.json` contains the data and its companion `summary.json` holds the list metadata and file digest. The data is written first and the summary last, so a backup that is listed is whole. The bundled store keeps its objects under `DAY_HOME/storage` (a folder only the store's own container writes). Do not edit or copy objects by hand: use **Download** and **Upload backup**, or the store tar below.
- There is no automatic cleanup for the owner. A member at their limit (10 by default) loses their oldest other copy when they restore, because the safety copy needs a slot. Keep at least one free slot for a safety copy and an extra slot if uploading. If full, download the copies you need from **Settings → Backups** and delete older ones there. Keep each downloaded file unchanged.
- If DayByDay answers `backup_busy`, your own requests or sync run are still finishing, or another backup or restore of yours is running. It never means that someone else is busy. Let the pending calls finish before trying again. If the browser loses the response, refresh the list and inspect the current records before retrying. A safety copy alone cannot confirm a successful restore.
- If the object store does not answer, a backup request answers `storage_unavailable` (503) and **Admin → Storage** says so. Check `./daybyday status` for the `storage` service, free space and the permissions of `DAY_HOME/storage`. An unavailable store never loses a listed backup, and nothing is written elsewhere meanwhile. A damaged file or an unsupported format needs a different trusted copy. Never edit checksums to force a restore.

## Start a new database

For a previous release that used a passphrase, first use that release's backup and verification procedure. Save access to the earlier checkout, configuration, database and any recovery material. Starting over **does not import** earlier local records, credentials or MCP keys. Google Tasks and Google Calendar remain with Google.

```sh
./setup.sh --recreate
```

Enter the Google owner address, review the prompt and type `RECREATE` only when you intend to start fresh. The installer stages a private configuration and builds both images before stopping services. It renames the old configuration to a sibling folder with suffix `.previous-<old-project>`, keeps the old PostgreSQL volume offline and creates a new Compose project. Setup carries over local HTTPS files, the configured Docker connector and your saved browser choice. If the connector has no saved browser choice, the [setup default](README.md#guided-production-installation) applies. Use `./setup.sh --recreate --no-web` to keep the new browser setup local. Settings backups stay in the archived installation directory. Download any required copies before recreation. **No MCP key is issued automatically.** Complete owner sign-in and first setup locally, then enable the needed MCP scopes in Settings.

After a normal installation, use `./setup.sh` without recreation for subsequent updates. A missing volume can mean the wrong Docker context. Check `docker context show` and the original installation location before continuing. Never run `docker volume prune` during recovery.

## Export a current database

Run `./daybyday backup` with the services running. The CLI streams a custom PostgreSQL dump to a private temporary file, checks its catalogue with `pg_restore --list` and publishes it under `DAY_HOME/exports`. Next to it goes `daybyday-<time>.store.tar`, a tar of every attachment and backup object made through the S3 API by the one-shot `files` service (`--export-store`) and checked as a readable tar. The dump alone no longer holds attachments or Settings backups, so keep the pair together. The default home is `$HOME/.local/share/daybyday`. The export includes the Security and Knowledge schemas, migration histories, questions, answers, tags and activity. It also retains any [inactive schema from an earlier release](../backend/tools/migration-tool.md#upgrade-and-recovery-guarantees). The export holds each member's Google refresh token only as an encrypted payload in `security.google_grants`. The key that opens it, `user-grants.key` in `DAY_HOME/google`, is not in the export, so members connect Google again after a restore on another computer. The export excludes live Google records, the owner's grant, the MCP key, local HTTPS material, the tunnel token and the mail and OpenAI settings, which live in private files rather than the database. Use a Settings backup to keep those settings. Restoring a format 2 export from before Questions were introduced creates an empty Knowledge schema. Exports with the earlier tag arrays [upgrade automatically](../backend/tools/migration-tool.md#convert-existing-question-tags).

**These exports are plaintext and manual.** Keep copies on a private, access-controlled device, set files to 0600 and folders to 0700, and exclude them from sync. There is no automatic retention. The application does not encrypt or transfer exports to OneDrive. A catalogue check alone cannot prove that a dump can be restored.

## Isolated restore drill

Only restore a trusted dump from this database format. PostgreSQL archives can execute database commands. Use a new path, a private copy of the export and the appropriate Google account address. Replace the sample filename and address.

```sh
./daybyday build
export DAY_HOME="$HOME/.local/share/daybyday-restored"
./daybyday restore --dump "$HOME/private-backups/daybyday-20261201-103000.dump" --owner owner@gmail.com \
  --store "$HOME/private-backups/daybyday-20261201-103000.store.tar"
./daybyday status
```

The restore command refuses an existing destination. It initializes a separate project, restores in a single transaction, applies the restricted EF migration and grants, and with `--store` imports the tar into the new project's own store (each entry must be a regular file with a valid key, so a hostile tar is refused and nothing else changes). It then stops the services and prints the new local CA fingerprint. Without `--store` it says that attachments and Settings backups were not restored. The tar file must be owner-only (mode `0600`), like the dump. No app, credentials or connector are activated. For a synthetic rehearsal use [the local drill](../execution-guide.md#disposable-compose-drill).

Before using the restored installation, stop the original project from a shell with the original `DAY_HOME`. In the new shell run `./daybyday up`, [trust its CA](README.md#trust-https) and complete [owner setup](../integrations/google-calendar.md#first-use-and-sign-in) locally. Check **Questions** and **Activity**. Generate a new MCP key only when needed. Set the chosen `DAY_HOME` in future shells. To switch back, run `./daybyday down` in the restored shell before restarting the original project.

## Return to the previous release

[Disable browser access](../integrations/cloudflare-tunnel.md#disable-browser-access-only) before reverting to a release without sign-in. Stop the upgraded services and use the checkout and build that created the pre-upgrade export to [restore it separately](#isolated-restore-drill). For example, use `92c1e8b` for an export from that array-based Questions release. Changes since that export will be absent. Do not run earlier binaries on the upgraded volume. A release from before the object store reads backups from `DAY_HOME/backups` and attachment bytes from the database: the one-time import leaves both in place, but backups and attachments created after the upgrade exist only in the store, so download any you need first.

For rollback after a full recreation, stop the new project first. Preserve its directory under a different name. Return the archived configuration to its original path, including its original project name. Use the matching earlier checkout, tools and images to start the previous database. The earlier release may require its original credentials. Never attach the new application to the old volume or import old dumps into the new schema. After rollback, check whether external services still reflect actions taken by the newer release. An offline volume and its matching configuration are sensitive. Keep them private until you have confirmed which installation to retain.
