# Exports, recreation and rollback

## Choose a backup

| Goal                                                                                    | Create                                                                             | Restore                                                                                      |
| --------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------- |
| Save or transfer DayByDay records                                                       | [Settings → Backups](../frontend/README.md#backups) saves a `.daybyday.json` file. | Review the selected copy in Settings and confirm replacement of local records.               |
| Preserve the full PostgreSQL database before a release or recover a failed installation | [`./daybyday backup`](#export-a-current-database) creates a `.dump` file.          | Use the [isolated CLI procedure](#isolated-restore-drill) with a new installation directory. |

Both formats contain private plaintext. Keep a copy on a separate private device. Activity can include edited or removed Google task and calendar fields and deleted answers. Neither format includes live Google records, Google credentials, the MCP key, the tunnel token, browser preferences or local certificates. A restore cannot reverse actions at Google. Downloading an existing Settings backup does not refresh its contents.

## Restore from Settings

Use the [installed workspace](https://localhost:7443/) with Docker running. The Vite demo has no database. Open **Settings → Backups**. Choose **Create backup**, then **Download** on the new row. This saves the six application tables, including versioned questions, ordered tag associations, schedules, run history and the activity log with linked details. The database schema, grants and migration history stay with the installation. Earlier version 1 files still load. Files containing field comparisons require a release with [activity changes](../backend/tools/migration-tool.md#activity-changes) support.

1. Choose an existing row or use **Upload backup** to import a trusted `.daybyday.json` file from another installation. DayByDay verifies the file format, version, checksum, fields and relationships before saving it. Uploading creates a separate copy and leaves the current records intact. PostgreSQL archives and SQL scripts require separate tools.
2. Finish edits and stop automated clients temporarily. Select **Restore**, check the original date and record counts, type `RESTORE` and choose **Restore database**. This replaces the full local collection, including the activity log. It does not merge changes.
3. DayByDay validates the saved file again. It creates a **Safety copy** before replacing the records in one database transaction. A failed safety copy prevents replacement. If a later write fails, PostgreSQL rolls back the transaction. A completed safety copy remains in the list even if restoration failed.
4. Refresh other open tabs and check **Questions**, **Activity** and **Runs**. Review restored routines before enabling them. Restored schedules are paused and queued runs are cancelled so pending work cannot replay. This also applies when returning to a safety copy.
5. To undo a restore, check the date of the **Safety copy** taken immediately before it and restore that entry. This creates a new safety copy of the current data. Restart automation clients after reviewing the restored records and their access.

### Storage and troubleshooting

- Settings accepts up to **32 MiB per file** and stores up to **100 copies**, including uploads and safety copies. Both the selected file and the current data must fit to restore. For a larger database, use the command-line export and isolated restore.
- The app stores each backup in its own directory under `DAY_HOME/backups`. The default location is `$HOME/.local/share/daybyday/backups`. Directories use mode `0700` and files use `0600`. The file `backup.daybyday.json` contains the data. Its companion `summary.json` holds the list metadata and file digest. Keep both together.
- There is no automatic cleanup. Keep at least one free slot for a safety copy and an extra slot if uploading. If full, download copies you need, stop the project with `./daybyday down`, move complete older backup directories to private storage outside the installation, then run `./daybyday up`. Preserve the data files unchanged.
- If DayByDay is busy, let pending calls finish before trying again. If the browser loses the response, refresh the list and inspect the current records before retrying. A safety copy alone cannot confirm a successful restore.
- If storage is unavailable, check free space, ownership and permissions. A damaged file or an unsupported format needs a different trusted copy. Never edit checksums to force a restore.

## Start a new database

For a previous release that used a passphrase, first use that release's backup and verification procedure. Save access to the earlier checkout, configuration, database and any recovery material. Starting over **does not import** earlier routines, run history, local planning records, credentials or MCP keys. Google Tasks and Google Calendar remain with Google.

```sh
./setup.sh --recreate
```

Enter the Google owner address, review the prompt and type `RECREATE` only when you intend to start fresh. The installer stages a private configuration and builds both images before stopping services. It renames the old configuration to a sibling folder with suffix `.previous-<old-project>`, keeps the old PostgreSQL volume offline and creates a new Compose project. Only the local HTTPS files and a configured Docker connector carry over. Settings backups stay in the archived installation directory. Download any required copies before recreation. **No MCP key is issued automatically.** Open local Settings to reconnect Google and enable the needed MCP scopes.

After a normal installation, use `./setup.sh` without recreation for routine updates. A missing volume can mean the wrong Docker context. Check `docker context show` and the original installation location before continuing. Never run `docker volume prune` during recovery.

## Export a current database

Run `./daybyday backup` with PostgreSQL running. The CLI streams a custom PostgreSQL dump to a private temporary file, checks its catalogue with `pg_restore --list` and publishes it under `DAY_HOME/exports`. The default home is `$HOME/.local/share/daybyday`. The export includes the three schemas, migration histories, questions, answers, tags, routines, runs and activity. The export excludes live Google records and grants, the MCP key, local HTTPS material and the tunnel token. Restoring a format 2 export with only the two original schemas creates an empty Knowledge schema. Exports with the earlier tag arrays [upgrade automatically](../backend/tools/migration-tool.md#convert-existing-question-tags).

**These exports are plaintext and manual.** Keep copies on a private, access-controlled device, set files to 0600 and folders to 0700, and exclude them from sync. There is no automatic retention. The older scheduled backup worker, encrypted backup pairs, OneDrive transfer and recovery kit are outside this release. A catalogue check alone cannot prove that a dump can be restored.

## Isolated restore drill

Only restore a trusted dump from this database format. PostgreSQL archives can execute database commands. Use a new path, a private copy of the export and the appropriate Google account address. Replace the sample filename and address.

```sh
./daybyday build
export DAY_HOME="$HOME/.local/share/daybyday-restored"
./daybyday restore --dump "$HOME/private-backups/daybyday-20261201-103000.dump" --owner owner@gmail.com
./daybyday status
```

The restore command refuses an existing destination. It initializes a separate project, restores in a single transaction, applies the restricted EF migration and grants, stops the database and prints the new local CA fingerprint. No app, credentials or connector are activated. For a synthetic rehearsal use [the local drill](../execution-guide.md#disposable-compose-drill).

Before using the restored installation, stop the original project from a shell with the original `DAY_HOME`. In the new shell run `./daybyday up`, [trust its CA](README.md#trust-https) and check Questions, routines and activity locally. Review enabled schedules before connecting Google. Generate a new MCP key only when needed. Set the chosen `DAY_HOME` in future shells. To switch back, run `./daybyday down` in the restored shell before restarting the original project.

## Return to the previous release

To return to the array-based Questions release, stop the upgraded services and use the earlier checkout (`92c1e8b`) and its build to [restore the pre-upgrade export separately](#isolated-restore-drill). Changes since that export will be absent. Do not run earlier binaries on the upgraded volume.

For rollback after a full recreation, stop the new project first. Preserve its directory under a different name. Return the archived configuration to its original path, including its original project name. Use the matching earlier checkout, tools and images to start the previous database. The earlier release may require its original credentials. Never attach the new application to the old volume or import old dumps into the new schema. After rollback, check whether external services still reflect actions taken by the newer release. An offline volume and its matching configuration are sensitive. Keep them private until you have confirmed which installation to retain.
