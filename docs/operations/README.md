# Operate an installation

[Setup](../setup.md) creates the installation. Run these commands from the checkout, with the same `ENV_HOME` as the installation.

| Command                                     | Effect                                                                                                                              |
| ------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------- |
| `./setup.sh`                                | Build this checkout and update. Data and settings stay.                                                                             |
| `./daybyday up`                             | Migrate the database and start. Apply changed host settings.                                                                        |
| `./daybyday down`                           | Stop everything, including the tunnel. Data stays.                                                                                  |
| `./daybyday status`                         | Show the services.                                                                                                                  |
| `./daybyday doctor`                         | Check Docker, HTTPS and the sign-in page.                                                                                           |
| `./daybyday backup`                         | Export the database and the stored files. See [recovery](recovery.md).                                                              |
| `./daybyday restore`                        | Restore an export into a new, empty `ENV_HOME`.                                                                                     |
| `./daybyday renew`                          | Replace the local HTTPS certificate. Trust it again, then `down` and `up`.                                                          |
| `./daybyday google configure --client FILE` | Replace the Google client.                                                                                                          |
| `./daybyday openai configure --model MODEL` | Replace the OpenAI key and the host's model and level.                                                                              |
| `./daybyday twilio configure`               | Replace the access to Twilio for [text messages](sms.md).                                                                           |
| `./daybyday twilio remove`                  | Remove that access.                                                                                                                 |
| `./daybyday tunnel …`                       | Manage the [tunnel](../setup.md#5-open-it-to-other-devices-optional). `tunnel check --sms` also tests the routes for text messages. |

`up` and `down` end every browser session. People sign in again.

## What runs

| Service    | Role                                                                                                                      |
| ---------- | ------------------------------------------------------------------------------------------------------------------------- |
| `app`      | The web app, the API, MCP and the workers for sync and messages. It has no volume and no file of its own.                 |
| `postgres` | The database, in the `pgdata` volume. No published port.                                                                  |
| `storage`  | The object store for attachments, backups and the files of email that waits, under `ENV_HOME/storage`. No published port. |
| `tunnel`   | The optional Cloudflare connector.                                                                                        |

Only `127.0.0.1:7443` is published. Do not publish other ports.

## When something fails

1. Run `./daybyday status` and `./daybyday doctor`. Check free disk space and `docker context show`.
2. Read the logs with `docker logs <container>`. Treat them as private.
3. "Database volume missing" usually means another Docker context. Never run `docker volume prune`.
4. `storage_unavailable` means that the object store does not answer. Tasks, events and questions keep working. Attachments, backups and email with files wait.
5. `encryption_unavailable` means that DayByDay runs without its installation key or with another one. Put the right `app/vault-key` back and run `./daybyday up`. [Never delete it](../security/encryption.md#keep-the-installation-key).
6. A message that waits or fails has its reason under **Messages**, and a mailbox that stopped has it under **Settings → Messages**. For [text messages](sms.md#watch-it) also look at **Admin → SMS**, and for [email](../integrations/email.md#fix-a-problem) at its guide.
7. For a leaked key or a lost device, follow the [response steps](../security/README.md#respond-to-exposure).
