# Local second factor with WebAuthn

The second factor starts disabled. Once enabled, every unlock requires the passphrase and confirmation on an authenticator. The authenticator never receives the passphrase or decrypts the data key. The server requires a valid signature and user verification, such as local biometrics or the device PIN.

## Prepare and enable

1. Confirm you can unlock the [recovery kit](../operations/README.md#encrypted-recovery-kits) with its passphrase, create a recent backup and [rehearse a restore](../operations/recovery.md#isolated-restore-drill). If you lose the authenticator, you will need the unlocked kit and a valid backup to create a new installation. Changes since the last backup may be lost.
2. On Linux or macOS, open [https://localhost:7443](https://localhost:7443) with the local certificate trusted in an up-to-date browser that supports [WebAuthn JSON handling](https://developer.mozilla.org/en-US/docs/Web/API/PublicKeyCredential/toJSON). Keep the hostname `localhost` in the URL. Use an authenticator that supports discoverable credentials and user verification. If your credential manager allows key synchronization, this credential may sync too. For local-only storage, choose a compatible hardware authenticator or a manager configured to keep credentials on the device.
3. Unlock the vault. In **Settings → Security**, find **Second factor · WebAuthn**, enter the passphrase and select **Enable second factor**. Choose the authenticator and confirm with a PIN or biometrics. Each installation accepts one credential at a time.
4. Wait for the vault to lock after the change. Enter your passphrase and approve the browser prompt. Confirm in **Settings** that the second factor is enabled. Lock again and cancel the next authenticator prompt. The screen should stay locked.
5. To remove or replace the factor, select **Disable second factor** and confirm with your passphrase and current authenticator. The session ends. Test passphrase-only unlock before deleting the old key in your credential manager. Register a new one if needed. Disabling the factor locally leaves the key on the device.

## Troubleshooting

- If WebAuthn is unavailable, check HTTPS, the localhost name, port, CA trust and authenticator verification settings. Prefer a dedicated browser profile so other local sites do not present credentials with the same name.
- A new attempt in the same tab or another tab of the same browser replaces the previous challenge for that operation. Each challenge expires in 90 seconds. After an error or cancellation, return to the screen and start again. If the browser created a credential but the server rejected the passphrase, the credential may remain on the device without a DayByDay registration. Check registration status before deleting it.
- If you lose the authenticator, recover to a new installation with the kit and retire the old installation. Recovery invalidates the previous second factor. Register again. Deleting configuration files or removing the key from the device cannot disable the factor required by the server.

## Protocol and protection

The [server implementation](../../dotnet/DayByDay.Security.Business.WebAuthn/Protocol/WebAuthnCeremony.cs) uses [Fido2NetLib 4.3.3](https://www.nuget.org/packages/Fido2/4.3.3) with RP ID `localhost`, exact origin `https://localhost:7443`, attestation `none`, ES256 or RS256 and `userVerification: required`. The ceremonies follow [WebAuthn](https://www.w3.org/TR/webauthn-3/). The private key stays with the authenticator. DayByDay receives no biometric data. The server checks the opaque user handle, origin, credential ID, challenge, signature and counter when supported. A counter that always returns zero cannot detect cloning.

| Route                                 | Access and purpose                                                                                                                                                                                                       |
| ------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| GET `/api/webauthn/status`            | Requires an unlocked session. Reports whether the factor is enabled.                                                                                                                                                     |
| POST `/api/webauthn/options`          | Requires CSRF and a valid origin. Reports whether a factor is required and generates an unlock challenge when needed. With `disable: true`, it also requires an unlocked session and generates a removal-only challenge. |
| POST `/api/webauthn/register-options` | Requires an unlocked session and CSRF. Creates registration options only when no factor is enrolled.                                                                                                                     |
| POST `/api/webauthn/configure`        | Requires a session, CSRF, passphrase and registration or removal proof. The handler conditionally replaces the envelope and locks the vault.                                                                             |
| POST `/api/session/unlock`            | Requires CSRF and the passphrase. If a factor is active, the handler also requires `assertion` and persists the counter before opening the session.                                                                      |

Random 32-byte challenges live in memory only. Each antiforgery cookie has one pending attempt per operation. Registration and removal also bind the challenge to the session cookie. The server consumes each challenge before verifying the response. Restarting drops pending challenges.

Local observers can see whether the factor is enabled. Unlock options omit credential IDs. The machine key encrypts the identifier, opaque user handle, public key, backup eligibility and counter inside the authenticated envelope. As with other local database state, detecting full replacement with an older version requires an independent reference.

## Test evidence

Run `dotnet test tests/DayByDay.Common.Infrastructure.Test.IntegrationTest -c Release --filter FullyQualifiedName~WebAuthnTests`. Tests use synthetic ES256 keys generated in memory and the real verifier. They cover registration, signatures, replay, counter regression, missing user verification, browser and operation changes, expiry, corruption and an incorrect origin. Test compatibility with your own hardware and system credential managers on the target machine.
