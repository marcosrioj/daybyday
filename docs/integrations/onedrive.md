# Personal OneDrive backups

Uploads and recovery run on demand outside Docker using the SDK specified in [global.json](../../global.json). The backup service remains isolated from the internet and the local app stays disconnected. Use this procedure for an authorized manual test. Automated tests use synthetic responses.

## Register a public client

1. In [Microsoft Entra](https://entra.microsoft.com/), open **Identity → Applications → App registrations → New registration**. Use the name DayByDay and select personal Microsoft accounts. Copy the **Application (client) ID** from the overview. You need permission to register the application.
2. Under **Authentication**, configure the mobile and desktop application platform. Register the single native URI `http://127.0.0.1:1462/onedrive/callback` for both Linux and macOS. To use an IP address with HTTP, follow the [manifest editing instructions](https://learn.microsoft.com/entra/identity-platform/reply-url#prefer-127001-over-localhost). Depending on the editor version, add an InstalledClient entry to `replyUrlsWithType` or a URI to `publicClient.redirectUris`. Check the result on the native platform. If the directory rejects the address, stop. Never use a wildcard. A public client needs no secret.
3. In **API permissions → Add a permission → Microsoft Graph → Delegated permissions**, select `Files.Read` to read and verify the destination and recover backups. Add `Files.ReadWrite` only for uploads. You need neither User.Read nor application permissions. **Delegated write consent allows changes to every file in the account.** The special [AppFolder](https://learn.microsoft.com/graph/onedrive-sharepoint-appfolder) may point elsewhere, so the CLI skips `approot`. The [resumable upload](https://learn.microsoft.com/graph/api/driveitem-createuploadsession?view=graph-rest-1.0) uses delegated Files.ReadWrite for the exact path.
4. In personal OneDrive on the web, check **Documents → Apps → daybyday**. If missing, create the folder hierarchy manually only if this is your intended destination. The web interface may localize the displayed name. The CLI requires the literal Graph path `Documents/Apps/daybyday` and accepts no substitute.
5. At the repository root, use an interactive terminal with the system browser available. Run `dotnet run --project dotnet/DayByDay.Tools.Integrations -- onedrive check`. Review the scope, type `YES` and enter the application ID. The system browser handles personal account authorization using PKCE S256 and a single-use state. The temporary listener runs on the host. When you return to the terminal, check the masked account identifier and the folder path.

## Upload a backup

1. Run `./daybyday backup` for a new backup. Wait for completion and record the UUID. For an existing backup, start with `./daybyday verify UUID`.
2. Run `dotnet run --project dotnet/DayByDay.Tools.Integrations -- onedrive upload`. Enter only the UUID when prompted for the backup ID. The CLI uses the same `DAY_HOME` as the local management script. It reads the backup root and recipient from `config.json` and the pinned public key from `app/verify.pem`.
3. The CLI verifies the ECDSA signature, recipient, format, ID, size and SHA-256 hash before requesting consent. Review the broad write scope, type `YES`, enter the application ID and authorize in the browser. Check the account and folder and type `YES` again to upload. The same session rechecks the owner, drive, item and path for each file. Local consent covers this operation only.
4. The CLI uploads only the encrypted bytes held in memory, followed by the authenticated manifest. The backup limit is 128 MiB. Upload sessions use 5 MiB chunks and the `fail` conflict policy. The temporary pre-authorized URL never receives the Graph Bearer token. The CLI downloads the uploaded content to verify its hash before displaying **Remote content verified**. The design review considered the [simple upload API](https://learn.microsoft.com/graph/api/driveitem-put-content?view=graph-rest-1.0). Using one protocol simplifies reconciliation.
5. If interrupted, keep your local backup. During the session, the client checks outstanding byte ranges and respects Retry-After values up to 60 seconds. In a later session, enter the same UUID. The CLI compares any existing file before proceeding. Conflicts or a changed destination prevent overwrites. All operations are manual. The CLI has no persistent queue, link sharing, remote deletion, automatic upload or storage of temporary URLs.

## Recover without the old installation

1. Gather the matching [recovery kit](../operations/README.md#encrypted-recovery-kits), kit passphrase, backup UUID and public client registration. On the new machine with the project, SDK and [host tools](../operations/README.md#host-packages-and-docker-access), export the public verification files to a new or empty local folder. Use the actual kit path and enter its passphrase only at the hidden prompt.

   ```sh
   KIT="$HOME/DayByDay/kit"
   ./daybyday export-verification --kit "$KIT" --out "$HOME/DayByDay/verification"
   ```

2. Compare the displayed fingerprint with the one you recorded separately. If they match, run `dotnet run --project dotnet/DayByDay.Tools.Integrations -c Release -- onedrive download`. Enter the UUID and the absolute, canonical path to the **exported folder** containing only `verify.pem` and `verify.sha256`. The download needs no database or private key material.
3. Review and authorize `Files.Read`. Check the account and destination, then confirm the download. The CLI verifies the backup and manifest against the kit's public key and stores them in a private temporary folder. Record the displayed path. Authenticity still depends on independent trust in the kit.
4. With Docker ready, run `./daybyday restore --dry-run UUID --kit "$KIT" --from "/temporary/folder"` using the actual UUID and temporary path. This step uses the original kit. The isolated utility checks the recipient, decrypts the backup, restores it and tests opening the vault. On macOS use canonical physical paths for Docker Desktop. If the rehearsal fails, stop before promotion. Once you have checked the rehearsal, remove the temporary folder identified by the CLI.

## Troubleshooting and revocation

- For `callback_unavailable` or AADSTS50011, check port 1462, the client type and the registered URI.
- For `wrong_folder`, `not_found`, `folder_moved` or `conflict`, check the account, path and IDs before authorizing again.
- For `quota`, wait. For `disk_full`, check free space in OneDrive. If the CLI reports `remote_mismatch`, discard the result as evidence of recovery.
- Pre-authorized URLs require HTTPS on subdomains of `1drv.com` or `onedrive.live.com`. Automatic redirects are disabled and the client rejects other routes.

Exiting the command discards the local session. To revoke access at the provider, remove DayByDay under [Microsoft account app permissions](https://account.live.com/consent/Manage). Uploaded files remain in OneDrive.

Run `dotnet test tests/DayByDay.Tools.Test.Integrations -c Release` to simulate resumption, a change of drive, replay, tampering and recovery. Live consent, Graph traffic and an end-to-end rehearsal with files from a test account remain pending. The native test restored a signed backup to PostgreSQL after the adapter downloaded its bytes over a simulated HTTP transport.
