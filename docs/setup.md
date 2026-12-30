# Set up DayByDay from zero

This is the only guide for configuring an environment. Follow it from top to bottom on a new computer. Sections 5 to 8 are optional: without them people can still sign in, plan and sync with Google from the computer that runs DayByDay.

| You need                                                                                 | For                                                                                                                                        |
| ---------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------ |
| A Linux or macOS computer with [Docker](https://docs.docker.com/get-started/get-docker/) | Running DayByDay                                                                                                                           |
| A [Google Cloud](https://console.cloud.google.com/) project                              | Sign-in, and the Google integration                                                                                                        |
| An [OpenAI Platform](https://platform.openai.com/api-keys) key (optional)                | Understanding [messages](integrations/messages.md#let-openai-help): tasks and events in email and texts, and answers in people's own words |
| A domain in a [Cloudflare](https://dash.cloudflare.com/) account (optional)              | Reaching DayByDay from other devices, assistants and notifications about new email                                                         |
| A [Twilio](https://console.twilio.com/) account (optional)                               | Text messages: reminders on a phone and answers about an appointment                                                                       |

The examples use `app.example.com` for the browser hostname and `mcp.example.com` for the MCP hostname. Replace both. Links to DayByDay itself open the local address, `https://localhost:7443/`, and work once it runs. In Google Cloud, check that the right project is selected at the top of each page.

## 1. Prepare the computer

1. Use a private account on an x86-64 or ARM64 computer. Keep TCP port 7443 free on loopback.
2. Check out this repository and run every command from its root as your regular user, never with `sudo`.
3. Prepare the host tools. The script checks Python 3.10+, OpenSSL 3, [Docker Engine](https://docs.docker.com/engine/install/) 28+ ([Docker Desktop](https://docs.docker.com/desktop/setup/install/mac-install/) on macOS), Compose and Buildx, and asks before it installs anything.

   ```sh
   ./setup.sh --prerequisites-only
   ```

The installation lives in `$HOME/.local/share/daybyday`. To use another folder, export `ENV_HOME` with an absolute private path outside the checkout, and export the same value in every later shell. Avoid network drives, symbolic links and folders that sync to a cloud.

## 2. Create the Google client

One Google Cloud project serves every person who uses this installation.

1. [Create a project](https://console.cloud.google.com/projectcreate) in Google Cloud.
2. Open each API and choose **Enable**: [Google Tasks API](https://console.cloud.google.com/apis/library/tasks.googleapis.com), [Google Calendar API](https://console.cloud.google.com/apis/library/calendar-json.googleapis.com) and [Gmail API](https://console.cloud.google.com/apis/library/gmail.googleapis.com). Also enable [Cloud Pub/Sub API](https://console.cloud.google.com/apis/library/pubsub.googleapis.com) if you plan to do [section 7](#7-hear-about-new-email-sooner-optional).
3. Open the [Google Auth Platform](https://console.cloud.google.com/auth/overview). Under [**Branding**](https://console.cloud.google.com/auth/branding), enter the app name and a support email. Under [**Audience**](https://console.cloud.google.com/auth/audience), choose **External**. If you will do [section 5](#5-open-it-to-other-devices-optional), also fill in these fields under Branding. The pages are public and work once section 5 is done.

   | Field                             | Value                             |
   | --------------------------------- | --------------------------------- |
   | Application home page             | `https://app.example.com/`        |
   | Application privacy policy link   | `https://app.example.com/privacy` |
   | Application terms of service link | `https://app.example.com/terms`   |
   | Authorized domains                | `example.com`                     |

   Enter the addresses exactly like this. An address with `#`, such as `/#/privacy`, opens the sign-in page, and Google's review refuses it.

   Read both texts first. You are the one who offers them to the people who sign in.

4. Under [**Data Access**](https://console.cloud.google.com/auth/scopes) **→ Add or Remove Scopes**, add these scopes and save.

   | Scope                                                   | Used for                                                    |
   | ------------------------------------------------------- | ----------------------------------------------------------- |
   | `openid`                                                | Sign-in                                                     |
   | `https://www.googleapis.com/auth/userinfo.email`        | The verified address of the account                         |
   | `https://www.googleapis.com/auth/tasks`                 | Task lists and tasks                                        |
   | `https://www.googleapis.com/auth/calendar.events.owned` | Events of the main calendar                                 |
   | `https://www.googleapis.com/auth/gmail.send`            | Sending email and reminders by email                        |
   | `https://www.googleapis.com/auth/gmail.readonly`        | Saving, sorting and reading email                           |
   | `https://www.googleapis.com/auth/gmail.modify`          | Drafts, labels, stars, archive, read status, spam and Trash |

5. Under [**Clients**](https://console.cloud.google.com/auth/clients) **→ Create Client**, choose **Web application**. Add these **Authorized redirect URIs** exactly, without a trailing slash. Leave **Authorized JavaScript origins** empty. The second one is only for [section 5](#5-open-it-to-other-devices-optional).

   ```text
   https://localhost:7443/api/session/google/callback
   https://app.example.com/api/session/google/callback
   ```

6. Create the client and download its JSON file to a private folder outside the checkout.

### Let anyone with a Google account connect

DayByDay has no list of allowed or test users. Google does while the app's publishing status is **Testing**: only the accounts under [**Audience → Test users**](https://console.cloud.google.com/auth/audience) can connect Tasks, Calendar or Gmail (at most 100), and their access expires after seven days. Signing in alone is not limited.

To remove that limit, choose [**Audience → Publish app**](https://console.cloud.google.com/auth/audience) and complete Google's [verification](https://support.google.com/cloud/answer/13463073) in the [**Verification Center**](https://console.cloud.google.com/auth/verification). The three Gmail scopes are [restricted](https://developers.google.com/workspace/gmail/api/auth/scopes), so Google can also ask for a security assessment. Until the app is verified, people see an "unverified app" warning and Google caps the number of new users. DayByDay cannot change any of this.

## 3. Install and start

1. Run the installer. It creates the private folder, builds the images, creates the database and starts the services.

   ```sh
   ./setup.sh
   ```

2. Give the host the Google client, and the OpenAI key if you have one. Then restart so the values apply.

   ```sh
   ./daybyday google configure --client "$HOME/private/client_secret.json"
   ./daybyday openai configure --model gpt-5-mini --reasoning low
   ./daybyday up
   ```

   Delete the downloaded JSON afterwards. For the OpenAI key, create a separate [project](https://platform.openai.com/settings/organization/projects) on the Platform, set its monthly budget under [Limits](https://platform.openai.com/settings/organization/limits), and create a restricted [key](https://platform.openai.com/api-keys) that may only write responses. Follow the cost under [Usage](https://platform.openai.com/usage). The [OpenAI guide](integrations/openai.md) explains the codes and costs.

3. Trust the local certificate. Setup prints the path and SHA-256 fingerprint of the certificate authority. Compare them, then import `ca.crt` into the browser or the system trust store. Never copy or import a private key.

   ```sh
   openssl x509 -in "${ENV_HOME:-$HOME/.local/share/daybyday}/app/ca.crt" -noout -fingerprint -sha256
   ```

4. Check the installation, then open [https://localhost:7443/](https://localhost:7443/) and choose **Sign in with Google**.

   ```sh
   ./daybyday doctor
   ./daybyday status
   ```

## 4. Make the first admin

Every account starts as a regular user, including the first one. Admin is a role in the database. Sign in once so the account exists, then set the role for it on the computer that runs DayByDay:

```sh
postgres=$(docker ps --filter label=com.docker.compose.service=postgres --filter name=daybyday --format '{{.Names}}')
echo "$postgres"
docker exec -i -u postgres "$postgres" psql -X -d daybyday -v ON_ERROR_STOP=1 \
  -c "UPDATE security.users SET role = 'admin' WHERE email = 'you@example.com'"
```

The first command must print one name. If it prints several, choose the container of this installation. The answer `UPDATE 1` means the role changed, and it applies to the next request. From then on, admins give the role to others under [**Admin → People**](https://localhost:7443/#/admin/people). The last admin cannot be removed, disabled or demoted in the app.

Open [**Admin → Variables**](https://localhost:7443/#/admin/variables) to decide who may join and how much each person may keep. Sign-up is open and unlimited until you change it. The [Admin guide](operations/admin.md) lists every variable.

## 5. Open it to other devices (optional)

A [Cloudflare Tunnel](https://developers.cloudflare.com/tunnel/) publishes DayByDay over HTTPS without opening a port. Use two hostnames: one for the browser, one for machines (assistants and notifications).

1. In the [Cloudflare dashboard](https://dash.cloudflare.com/), open [**Networking → Tunnels**](https://dash.cloudflare.com/?to=/:account/tunnels) and create a remotely managed tunnel. Choose Docker and copy only the token from the command it shows. Do not run that command.
2. Publish two applications in that tunnel, one for each hostname. For both, leave **Path** empty, choose **HTTP** and enter `app:8081` as the service. Keep the original Host header.
3. Under [**Caching → Cache Rules**](https://dash.cloudflare.com/?to=/:account/:zone/caching/cache-rules), bypass the cache for the browser hostname. Do not log query strings, headers or bodies. On the MCP hostname, turn off browser challenges, Access logins and rewrites.
4. Register the second redirect URI from [section 2](#2-create-the-google-client) on the same [Google client](https://console.cloud.google.com/auth/clients).
5. Add the connector. Setup asks for the browser hostname, the MCP hostname and the token (at a hidden prompt).

   ```sh
   ./setup.sh --cloudflare
   ```

6. Check the routes, then open `https://app.example.com/` from another network and sign in.

   ```sh
   ./daybyday tunnel status
   ./daybyday tunnel check
   ```

   `tunnel check --public-dns` skips the local resolver when a new name is not visible yet.

| To                                           | Run                                                                                          |
| -------------------------------------------- | -------------------------------------------------------------------------------------------- |
| Add a connector without the installer        | `./daybyday down`, `./daybyday tunnel configure --hostname mcp.example.com`, `./daybyday up` |
| Change the browser hostname                  | `./daybyday tunnel web --hostname app.example.com`, then `down` and `up`                     |
| Close the browser hostname only              | `./daybyday tunnel web --disable`, then `down` and `up`                                      |
| Match a route that points to `app:8082`      | `./daybyday tunnel origin --port 8082`, then `down` and `up`                                 |
| Remove the connector, its token and hostname | `./daybyday tunnel disable`, then `down` and `up`                                            |

- **502.** The route must name the port that `tunnel status` shows, and no other connector may use the same tunnel.
- **404 on a machine request.** Clear the **Path** field of the route.
- **`invalid_origin`.** The hostname in the browser differs from the saved one, or the app was not restarted.
- **`redirect_uri_mismatch` at Google.** Register the callback of the exact address you opened on the [Google client](https://console.cloud.google.com/auth/clients).

## 6. Hear about calendar changes sooner (optional)

Google Calendar can call DayByDay when an event changes. In [**Admin → Variables**](https://localhost:7443/#/admin/variables), set `ENV_SYNC_WEBHOOK` to `https://mcp.example.com/api/planning/sync/notify`. It applies to everyone at the next sync. Without it DayByDay reads each connected account every 15 minutes (`ENV_SYNC_POLL_MINUTES`).

## 7. Hear about new email sooner (optional)

Gmail can tell DayByDay at once that a mailbox changed. Without this DayByDay looks every two minutes at the mailboxes whose owners [save or sort email](integrations/email.md#how-new-email-arrives). It needs [section 5](#5-open-it-to-other-devices-optional) and no OpenAI key.

1. In Google Cloud, open [**Pub/Sub → Topics**](https://console.cloud.google.com/cloudpubsub/topic/list) with the project of [section 2](#2-create-the-google-client) selected. Create a topic such as `projects/my-project/topics/daybyday-mail`. Give `gmail-api-push@system.gserviceaccount.com` the **Pub/Sub Publisher** role on it.
2. Open [**IAM & Admin → Service Accounts**](https://console.cloud.google.com/iam-admin/serviceaccounts) and create a service account such as `daybyday-push@my-project.iam.gserviceaccount.com`. It needs no key and no role.
3. Open [**Pub/Sub → Subscriptions**](https://console.cloud.google.com/cloudpubsub/subscription/list) and create a **push** subscription on the topic with the endpoint `https://mcp.example.com/api/mail/push`. Enable authentication with the service account and leave the audience empty. Set the acknowledgement deadline to 120 seconds and retry with exponential backoff.
4. In [**Admin → Variables**](https://localhost:7443/#/admin/variables), set the three names. They serve every mailbox.

   | Variable                    | Example                                                |
   | --------------------------- | ------------------------------------------------------ |
   | `ENV_GMAIL_TOPIC`           | `projects/my-project/topics/daybyday-mail`             |
   | `ENV_GMAIL_SUBSCRIPTION`    | `projects/my-project/subscriptions/daybyday-mail-push` |
   | `ENV_GMAIL_SERVICE_ACCOUNT` | `daybyday-push@my-project.iam.gserviceaccount.com`     |

Nobody has to turn this on. It starts by itself with the next look at a mailbox, and is renewed before it ends.

## 8. Send text messages (optional)

People can get a [reminder by SMS](integrations/sms.md), answer it, text somebody about a task or an event, and see what anybody texts to their service number. Text messages are off until an admin turns them on.

**To try them, skip this section.** Set `ENV_SMS_MODE` to `simulation` under [**Admin → SMS**](https://localhost:7443/#/admin/sms) and follow the [first stage](operations/sms.md#turn-it-on-in-stages). No message leaves the computer, and it needs no account, no number and no tunnel. OpenAI gets the texts you try only if you [let it read them](integrations/messages.md#let-openai-help).

Real messages need [section 5](#5-open-it-to-other-devices-optional), a paid Twilio account and one Canadian number for each person who uses them. Read [what the rules say](integrations/sms.md#before-live-use) before you buy anything, and ask Twilio's support in writing which registration a Canadian local number needs for appointment messages inside Canada. Keep the answer.

### In the Twilio Console

The names are those of December 2026. Some accounts still show an older menu, where the same pages are under **Messaging**, **Verify** and **Admin**.

1. **Account.** Use an account, or a [subaccount](https://www.twilio.com/docs/iam/api/subaccounts), that nothing else uses, because its auth token opens everything in it. A [trial account](https://www.twilio.com/docs/usage/tutorials/how-to-use-your-free-trial-account) texts only up to five numbers that you verified there, so upgrade it before you text anybody else. Note the account SID (`AC…`).
2. **Number.** Under [**Communications → Phone numbers & senders**](https://www.twilio.com/docs/numbers-and-senders/phone-number-senders) **→ Phone Numbers → Buy a phone number**, choose a local number in Canada that can send and receive SMS. Note its SID (`PN…`).
3. **Messaging service.** Under [**Communications → Messaging → Services**](https://www.twilio.com/docs/messaging/services), create one with that number as its only sender. Note its SID (`MG…`). People whose messages come from a different business or name need another service, because an opt-out counts for all numbers of a service.

   | Page                 | Field                         | Value                                                         |
   | -------------------- | ----------------------------- | ------------------------------------------------------------- |
   | **Integration**      | Incoming messages             | Send a webhook to the service's own address, with `HTTP POST` |
   | **Integration**      | Request URL                   | `https://mcp.example.com/api/sms/inbound#rc=2&rp=ct,rt,5xx`   |
   | **Integration**      | Delivery status callback      | Empty. DayByDay names an address for each message             |
   | **Content settings** | Smart Encoding, MMS Converter | Off, so that people get exactly the approved words            |
   | **Sender pool**      | Senders                       | Only the number of step 2                                     |

   The part after `#` stays at Twilio and asks it to [try twice more](https://www.twilio.com/docs/usage/webhooks/webhooks-connection-overrides) when DayByDay does not answer.

4. **Opt-out.** On the **Opt-out** tab of that service, choose [**Enable advanced opt-out**](https://www.twilio.com/docs/messaging/tutorials/advanced-opt-out). Only Twilio's support can turn it off again. Then edit the words. Give every answer the first and last name of the person who uses the number, because the people they text do not know DayByDay, and add a contact to the help:

   | Section                            | Words                                                                                                           | Answer, for example                                                                               |
   | ---------------------------------- | --------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------- |
   | Opt-out                            | Keep the standard words                                                                                         | `Dana Rivers: you are opted out and will receive no more messages.`                               |
   | Opt-in                             | `START`, `UNSTOP`. **Remove `YES`,** which people write to agree to a time                                      | `Dana Rivers: messages are possible again. Nothing is sent before you agree to it.`               |
   | Help                               | `HELP`, `INFO`                                                                                                  | `This number sends messages from Dana Rivers, dana@example.com. Reply STOP to receive no more.`   |
   | **Add language → French**, opt-out | `ARRET`, `ARRETER`, `ARRETEZ`, `DESABONNER`, `DESABONNEMENT`, `DESINSCRIRE`, `DESINSCRIPTION`, `ANNULER`, `FIN` | `Dana Rivers: vous ne recevrez plus de messages. C'est confirmé.`                                 |
   | **Add language → French**, opt-in  | `COMMENCER`, `REPRENDRE`, `REABONNER`                                                                           | `Dana Rivers: les messages sont de nouveau possibles. Rien ne part sans votre accord.`            |
   | **Add language → French**, help    | `AIDE`                                                                                                          | `Ce numéro envoie des messages de Dana Rivers, dana@example.com. ARRET pour ne plus en recevoir.` |

5. **Countries.** Under [**Messaging → Settings → Geo permissions**](https://console.twilio.com/us1/develop/sms/settings/geo-permissions), leave only Canada on. Do the same for [Verify](https://console.twilio.com/us1/develop/verify/geopermissions).
6. **Codes.** Under **Identity → Verify → Services**, create a service with SMS as its only channel and [Fraud Guard](https://www.twilio.com/docs/verify/preventing-toll-fraud/sms-fraud-guard) on. Its name is in every code message. Note its SID (`VA…`). It is not the messaging service.
7. **API key.** Under **Settings → Account settings → API keys & auth tokens**, create a [restricted key](https://www.twilio.com/docs/iam/api-keys/restricted-api-keys) with only the permissions below. Note its SID (`SK…`) and the secret, which is shown once.

   ```text
   twilio/messaging/messages/create
   twilio/messaging/messages/read
   twilio/messaging/messages/list
   twilio/verify/verification/create
   twilio/verify/verification-check/create
   ```

### On the computer that runs DayByDay

```sh
./daybyday twilio configure
./daybyday up
./daybyday tunnel check --sms
```

The first command asks for the account SID and the key SID, then for two secrets at hidden prompts: the secret of the key, and the primary auth token of the account. Twilio signs what it sends with that token. If you made a [shared key](https://www.twilio.com/docs/usage/webhooks/webhook-shared-keys) for its signatures, enter that key instead, and the token stays at Twilio. The last command must report that both routes refused a request without a signature.

### In DayByDay

Open [**Admin → SMS**](https://localhost:7443/#/admin/sms). **Readiness for live messages** says what is missing.

1. Under **Settings**, set `ENV_SMS_VERIFY_SERVICE` to the `VA…` SID, `ENV_SMS_BUDGET` to what a month may cost, and `ENV_SMS_CURRENCY` and the `ENV_SMS_PRICE_…` variables to the [price list](https://www.twilio.com/en-us/sms/pricing/ca) of your account.
2. Choose **Add number** and enter the number with its `PN…` and `MG…` SIDs.
3. Choose **Edit** on that number. Record its registration with the proof, such as a case number and date, and that you checked the opt-out answers.

Nothing is sent yet. [Run text messages](operations/sms.md#turn-it-on-in-stages) turns it on in stages, starting with your own phone.

## 9. What each person does

Nothing here needs an admin.

1. [Sign in](https://localhost:7443/) with a provider. Today that is Google.
2. Create the key that [encrypts](security/encryption.md) their questions, answers and messages under [**Settings → Encryption**](https://localhost:7443/#/settings/encryption), when a notice asks for it. Only an account from before this protection has none.
3. Under [**Settings → Integrations**](https://localhost:7443/#/settings/integrations), connect the account and tick the permissions to allow. Tasks and calendar sync both ways. Mail is optional.
4. Under [**Settings → Messages**](https://localhost:7443/#/settings/messages), choose whether new [email](integrations/email.md) is saved here, [connect a phone](integrations/sms.md#connect-your-phone) where text messages are on, and choose what [OpenAI may do](integrations/messages.md#let-openai-help). All of it starts off.
5. Under [**Settings → MCP access**](https://localhost:7443/#/settings/mcp), copy the personal MCP address, `https://mcp.example.com/<user ID>`, and add it to an assistant that supports MCP with OAuth. The assistant opens DayByDay in the browser, where the person chooses its permissions and says whether DayByDay is their central memory. See [MCP](integrations/mcp.md).

## Settings reference

Host settings are environment variables. The installer creates and passes them, and a change needs `./daybyday up`. Everything an admin adjusts while DayByDay runs is a [variable in Admin](operations/admin.md#variables) instead.

| Variable                                                                                                                                         | Source                                            | Meaning                                                                                                                                                 |
| ------------------------------------------------------------------------------------------------------------------------------------------------ | ------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `ENV_HOME`                                                                                                                                       | Your shell                                        | Private folder of the installation. Used by the commands only.                                                                                          |
| `ENV_GOOGLE_CLIENT_ID`, `ENV_GOOGLE_CLIENT_SECRET`                                                                                               | `google configure`, saved in `day.env`            | The Google client for sign-in and integrations.                                                                                                         |
| `ENV_OPENAI_API_KEY`, `ENV_OPENAI_MODEL`, `ENV_OPENAI_REASONING`                                                                                 | `openai configure`, saved in `day.env`            | The one OpenAI key, and the model and reasoning level until an admin [saves others](operations/admin.md#variables).                                     |
| `ENV_TWILIO_ACCOUNT_SID`, `ENV_TWILIO_API_KEY`, `ENV_TWILIO_API_SECRET`, `ENV_TWILIO_SIGNING_SECRET`                                             | `twilio configure`, saved in `day.env`            | The Twilio account, its restricted API key, and the auth token or shared key that signs what Twilio sends.                                              |
| `ENV_VAULT_KEY`                                                                                                                                  | Created in `app/vault-key`                        | The [installation key](security/encryption.md#keep-the-installation-key), which encrypts the key of each person.                                        |
| `ENV_TLS_CERT`, `ENV_TLS_KEY`                                                                                                                    | Created in `app/`                                 | The local HTTPS certificate and key, as PEM text.                                                                                                       |
| `PGHOST`, `PGPORT`, `PGDATABASE`, `PGUSER`, `PGPASSWORD`, `PGSSLMODE`                                                                            | Compose                                           | The PostgreSQL connection.                                                                                                                              |
| `ENV_STORAGE_ENDPOINT`, `ENV_STORAGE_BUCKET`, `ENV_STORAGE_REGION`, `ENV_STORAGE_ACCESS_KEY`, `ENV_STORAGE_SECRET_KEY`, `ENV_STORAGE_PATH_STYLE` | Compose, keys created in `app/`                   | The [object store](backend/object-storage.md) for attachments, backups and the files of email that waits.                                               |
| `ENV_INSTALLATION`                                                                                                                               | Compose                                           | The name of this installation. When a database comes from another one, [messages wait](operations/sms.md#after-a-restore) until an admin releases them. |
| `ENV_WEB_HOSTNAME`, `ENV_MCP_HOSTNAME`, `ENV_MCP_PORT`                                                                                           | `tunnel web`, `tunnel configure`, `tunnel origin` | The public hostnames and the private port of the tunnel.                                                                                                |

Keep `day.env` and the `app` folder private (`0600` files, `0700` folders). Keep a copy of `app/vault-key` in another place than your [database exports](operations/recovery.md#export-the-database). Without it [nobody can open](security/encryption.md#keep-the-installation-key) the questions, answers, messages and saved backups of an export.

## Update, start over or remove

- **Update.** Take a [backup](operations/recovery.md#export-the-database), check out the new revision and run `./setup.sh` again. It keeps the data and the settings. When email is still under **Settings → Mail** in yours, read [Update to Messages](operations/update-to-messages.md) first.
- **Start over.** `./setup.sh --recreate` asks you to type `RECREATE`, renames the current folder to `<folder>.previous-<project>`, leaves its database volume offline and starts with an empty database. The HTTPS files and the tunnel carry over, and `day.env` does too between installations of the same release. Records and connections do not. This is also the way in from an installation that setup reports as made by another release: DayByDay does not convert older databases or backups, so run the `configure` commands of [section 3](#3-install-and-start) and [section 8](#8-send-text-messages-optional) again, then make the [first admin](#4-make-the-first-admin). The new database also knows no earlier [opt-out](operations/sms.md#after-a-restore) from text messages.
- **Remove.** Run `./daybyday down`, delete the [tunnel route](https://dash.cloudflare.com/?to=/:account/tunnels), the [push subscription](https://console.cloud.google.com/cloudpubsub/subscription/list), the [Google client](https://console.cloud.google.com/auth/clients) and the Twilio API key, and remove the certificate from the trust store. A number at Twilio costs rent until you release it there. The private folder and Docker volumes stay until you delete them.
