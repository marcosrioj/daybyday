# Local backups and recovery

Google Tasks and Calendar records stay at Google. Database backups cannot roll back provider changes or restore a Google authorization. [Reconnect Google](../integrations/google-calendar.md) after moving or restoring the installation. Pre-upgrade local planning records remain encrypted in the database and its backups.

A restore drill proves you can open encrypted records in a separate installation without the original database. **You need the encrypted backup, its manifest and the matching recovery kit.** Have the kit passphrase available to unlock `recovery.dby`. Run the first drill before storing personal data and repeat it after upgrades.

## Create and verify a backup

Run `./daybyday status` first. The CLI requires PostgreSQL and the backup worker to be running. It leaves service startup under your control.

- After `setup` or `down`, run `./daybyday up`. On first use, [trust the local CA and create your vault](README.md#trust-https) at [https://localhost:7443](https://localhost:7443). The queue stays empty until the vault exists.
- If a required service is missing while the app or worker is running, check for active work before restarting with `./daybyday down` followed by `./daybyday up`. If only the app is stopped, you can still request a backup of an existing vault.
- If the CLI cannot confirm a request, check `./daybyday status` for a recent request before retrying to avoid duplicates.

1. Request a backup in the web interface or run `./daybyday backup`. Keep the UUID. It confirms that the request entered the queue. The file may still be pending.
2. Run `./daybyday status` and wait for `completed`. The worker checks requests every ten seconds and looks up the last successful backup. Automatic backups run every six hours by default. Setup accepts intervals from 1 to 168 hours. After downtime, one backup covers a missed interval. A failed automatic backup normally delays the next attempt by about ten minutes. PostgreSQL holds the queue state. An exclusive directory lock serializes backup cycles. After an interruption in `running` state, the worker can count the request as successful only if a valid pair has already been published.
3. Look for `UUID.age` and `UUID.json` in the configured backup folder. Replace the sample UUID below with your own. This ID is public and can appear in shell history. Never put secrets in command arguments.

```sh
ID='00000000-0000-4000-8000-000000000001'
./daybyday verify "$ID"
./daybyday retention --days 7 --weeks 4 --months 6
```

The `verify` command validates the pair without decrypting it. Expect `OK` followed by the size in bytes. The `retention` command simulates a policy and lists deletion candidates. This example keeps every backup from the last seven days, the most recent backup in each of the four latest weeks and six latest months with backups, and every backup with a locally recorded successful drill. An invalid manifest stops the simulation. **No automatic process deletes backup files.** Allow for continued growth.

If you see `backup_failed`, run `./daybyday doctor` and check free space, folder access and the integrity of the public key. Keep the last valid pairs. Never edit the manifest or switch recipients during a backup.

### Format and limits

The utility and the server use the same PostgreSQL 19.0 base. [pg_dump](https://www.postgresql.org/docs/19/app-pgdump.html) streams a consistent, custom-format logical archive of data from the four schemas. The target release runs [EF migrations and the deployment permissions step](../backend/tools/migration-tool.md#upgrade-and-recovery-guarantees) before loading the data. Recovery does not use DDL from the backup. The utility requires recognized backup compatibility markers and matching PostgreSQL major versions for the server, `pg_dump` and `pg_restore`.

| Component                                                   | Contents or requirements                                                                                                                                                                                |
| ----------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Backup data                                                 | Protected owner envelope, tasks, history, calendar, audit records, routines and their runs.                                                                                                             |
| Excluded data                                               | In-memory sessions, MCP access grants, outbox, backup and lock requests, the `migrations` and `ef_migrations` tables in all four schemas, cluster roles and passwords.                                  |
| Private machine folder                                      | Infrastructure credentials, TLS material, machine secret, private signing key, public keys, configuration and any optional tunnel token and hostname. Do not transfer this folder as a recovery method. |
| [Encrypted recovery kit](README.md#encrypted-recovery-kits) | `recovery.dby` holds the key that opens the vault recovery envelope, the private age identity that decrypts the backup, the public key that verifies the manifest and its SHA-256 fingerprint.          |

The dump streams directly to [age 1.4.0](https://github.com/FiloSottile/age/releases/tag/v1.4.0). The backup worker knows only the public age recipient. Its pinned hash lives outside the database and the shared folder. The worker checks both process exit codes and writes only encrypted dump bytes to that folder. It syncs the files and the directory before reporting success.

The manifest payload contains the format version, UUID, UTC timestamp, PostgreSQL major version, schema versions, key ID, size and SHA-256 digest. An ECDSA P-256 signature with SHA-256 authenticates the original payload bytes. Both the payload and signature use Base64 in the JSON manifest. The worker publishes the manifest last. An interrupted partial file, a backup without its manifest or a symbolic link cannot form a valid pair.

## Isolated restore drill

Set `KIT` to the folder containing `recovery.dby` on this computer or a mounted USB drive. The CLI also accepts an [older plaintext kit](README.md#encrypt-an-existing-kit) without a kit passphrase. If the original machine is unavailable, obtain the same project revision, install the [prerequisites](README.md#prepare-the-machine) and gather the kit and encrypted backup pair.

For a pair copied from OneDrive, follow the [Graph recovery guide](../integrations/onedrive.md) or download both files through an authorized channel and keep their names unchanged. Once both files are local, restore requires no external account and does not authorize Graph.

To start the drill from the configured backup folder, use the backup ID from the [verification step](#create-and-verify-a-backup). Enter the kit passphrase at the hidden prompt. Compare the displayed SHA-256 fingerprint with the one saved at setup. Stop if they differ. To check the fingerprint before starting Docker, use [`export-verification`](../integrations/onedrive.md#recover-without-the-old-installation).

```sh
KIT="$HOME/DayByDay/kit"
./daybyday restore --dry-run "$ID" --kit "$KIT"
```

To run the drill without a previous configuration or from a different backup folder, provide `--from`.

```sh
SOURCE="$HOME/DayByDay/backups"
./daybyday restore --dry-run "$ID" --kit "$KIT" --from "$SOURCE"
```

You must own the local, private backup source folder. Its path must contain no symbolic links. The tool accepts only a UUID as the backup identifier. The drill uses a random Compose project, an internal network, disposable credentials and no published ports. It starts only the database and temporary processes. The web server, routine scheduler and periodic backup worker stay off.

The CLI unlocks the kit locally. It sends the age identity and public verification key through standard input to the temporary recovery container, which uses tmpfs. The isolated verifier receives the vault recovery key separately through standard input. Docker needs no access to the kit folder.

The CLI creates a private temporary folder under `$TMPDIR`, falling back to `$HOME` when the variable is empty or unset. With Docker Desktop, check that Docker can access that location and the backup folder. The CLI removes the temporary folder when the drill finishes.

```mermaid
flowchart LR
    Pair[Encrypted backup pair] --> Signature[Signature and age identity]
    Kit[Encrypted recovery kit] --> Unlock[Unlock in the local CLI]
    Unlock --> Signature
    Signature --> Hash[Hash private frozen copy]
    Hash --> Stream[Decrypt age stream]
    Schema[EF migrations and permissions] --> Restore[Transactional pg_restore]
    Stream --> Restore
    Restore --> Verify[Constraints and row counts]
    Verify --> AEAD[Sentinel and encrypted records]
    Unlock --> AEAD
    AEAD -->|Drill| Drop[Remove temporary volume]
    AEAD -->|Confirmed new installation| New[Rewrap keys and keep services stopped]
```

The temporary recovery tool makes a private copy of the ciphertext in tmpfs before decryption. Its current 512 MiB limit also covers other temporary files, so leave headroom. [pg_restore](https://www.postgresql.org/docs/19/app-pgrestore.html) runs as the non-superuser `migrator` in one data-only transaction with `--exit-on-error` and skips owners and privileges.

Verification requires exactly one owner row, empty excluded control tables, validated constraints and a successful sentinel check. It authenticates current and historical planning records, routine definitions and run results. Compare the displayed counts with what you expect for the backup date. The CLI prints `Restore and vault unlock verified.` on success. When you use the configured backup folder without `--from`, the command stores the ID and UTC time in a private `verified-*` file. The web interface does not yet display this separate result.

If the drill fails, check the kit and pair match, then check versions, permissions and available space. Try a trusted earlier backup pair. Never bypass signature verification. If a sudden interruption leaves disposable projects behind, identify them before freeing space. Preserve the active volume.

## Move to another machine or promote a backup

Run the drill above first, including when moving between macOS and Linux. Keep the current database, a recent verified backup and a rollback plan. Stop the old DayByDay installation with `./daybyday down` before starting a new one. The CLI refuses to promote over an existing database.

Set `SOURCE` to the folder containing the encrypted pair and `KIT` to the original kit folder. Choose three new, separate folders for configuration, the new kit and backups. Unlock the original kit, confirm the backup ID and choose separate passphrases for the new vault and new kit. Promotion uses no browser session.

```sh
NEW_HOME="$HOME/.local/share/daybyday-recovered"
./daybyday restore --promote "$ID" --kit "$KIT" --from "$SOURCE" \
  --new-home "$NEW_HOME" --new-kit "$HOME/DayByDay/recovered-kit" \
  --backups "$HOME/DayByDay/recovered-backups"
export DAY_HOME="$NEW_HOME"
./daybyday doctor
```

Promotion repeats verification in a new volume, retains the data key and envelope recovery key, replaces the machine secret and generates a new age recipient and signing identity. The new vault passphrase rewraps the data key. The new kit passphrase protects the new `recovery.dby`. Record the new verification fingerprint for future backups. [Local MCP](../integrations/mcp.md) starts with the recovered app. Recovery leaves the vault without a client key and the [optional tunnel](../integrations/cloudflare-tunnel.md) disabled. Register the second factor again if you used one.

Recovery recreates custom routine definitions in a paused state and keeps historical results. It cancels incomplete runs and invalidates previous authorization tickets. Preserve the original backup for auditing. Re-enable each routine only after reconciling any external effects.

Install the new CA from `$NEW_HOME/app/ca.crt` as described in the [installation guide](README.md#trust-https). Run `./daybyday up`, unlock with the new vault passphrase, check the tasks and calendar, create a new backup pair and run a drill with the new kit. For subsequent commands, set `KIT` to the path you supplied to `--new-kit`. **Older backups still need the original kit and its passphrase.**

To roll back, stop the recovered installation and select the previous configuration through `DAY_HOME`. Changes made after the switch will not merge. Never run both installations at once.

A failed promotion leaves a `restoring` marker in a blocked installation. Never delete the marker to start that installation. Keep the source intact and retry using other clean paths. Losing both the kit and the machine prevents recovery. Changing the passphrase or switching machines does not revoke earlier backups. Promotion keeps the same envelope recovery key.

## Rotate the data key offline

Rotation changes the key that encrypts content. It preserves the vault passphrase and the recovery kit. **If the decrypted kit was exposed, rotating the data key alone is insufficient.** The recovery key can still open the new envelope, and old backups remain readable with the corresponding kit.

1. Reserve enough space for a fresh backup, a temporary volume and a rewrite of all protected records. Use a private terminal. Keep the app stopped in all other windows during rotation.
2. Check that `DAY_HOME` and `KIT` refer to the current installation. Stop the installation and start rotation.

   ```sh
   ./daybyday down
   ./daybyday rotate-key --kit "$KIT"
   ```

3. Enter the kit passphrase when prompted. The CLI requires a stopped app. It creates and authenticates a new pair, completes an isolated restore drill, then prompts for the current vault passphrase without echoing it. It rejects a backup ID older than 30 minutes, already used for rotation or lacking a confirmed success. The tool checks the original machine key, passphrase and kit while holding an exclusive database lock.
4. The transaction re-encrypts planning items, history, routine names and definitions, and run results. The envelope receives a new revision with the same passphrase and recovery key. Rotation invalidates the MCP key and records completion in the audit log. PostgreSQL rolls back all changes if interrupted before commit. If the response was lost after commit, confirm the outcome before retrying. Each independent CLI invocation creates its own backup.
5. After success, run `./daybyday up`, unlock with the current passphrase and check tasks, history and routines. Queue a fresh backup and run another drill with the same kit. A configured tunnel reconnects at startup, but the previous MCP key remains invalid. Issue a new MCP key only if a client still needs access.

The [native drill](../../devops/local/docker/test-native.sh) inserts a corrupt routine record after the backup. It verifies rollback of items, history and the envelope, corrects the fault in the disposable environment, rotates the key and rejects a replay using the same backup.
