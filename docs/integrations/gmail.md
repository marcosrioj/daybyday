# Gmail sending and incoming email

DayByDay uses the [Google connection](google-calendar.md) for Gmail too. Gmail access is optional during Google sign-in. Declining it keeps Tasks and Calendar working.

With Gmail allowed:

- MCP clients with the `mail:send` permission can send plain-text email from the connected account. Each message is recorded in Activity with its recipients, subject, text and linked task or event.
- Gmail can notify DayByDay of new inbox messages through Google Cloud Pub/Sub. DayByDay asks the [ChatGPT model you choose](chatgpt.md#connect-chatgpt-to-the-app) whether each message needs a task, an event or nothing, then creates the record in Google.

DayByDay never records received messages on their own. Activity shows only the tasks and events created from email, with the source **Gmail**.

## Allow Gmail

1. In the Google Cloud project that holds your DayByDay web client, enable the **Gmail API**. To receive mail, also enable the **Cloud Pub/Sub API**.
2. Under **Google Auth Platform → Data Access**, add `https://www.googleapis.com/auth/gmail.send` and `https://www.googleapis.com/auth/gmail.readonly`. Both are restricted scopes. Keep the app in testing with your account as a test user, as described in the [Google setup](google-calendar.md).
3. Open **Settings → Google** and sign in again. Tick both Gmail permissions on the consent page.
4. Open **Settings → Mail**. **Connected** confirms that DayByDay can send and read mail. It needs both permissions.

Sending uses `gmail.send`. Receiving reads new messages with `gmail.readonly`. DayByDay cannot delete, label or change messages.

## Send email through MCP

Grant `mail:send` in **Settings → MCP access** only to clients that should send email. The `mail_send` tool takes an `email` object and the required `detail`.

| Field              | Rules                                                                                              |
| ------------------ | -------------------------------------------------------------------------------------------------- |
| `to`, `cc`, `bcc`  | Plain addresses such as `name@example.com`. At least one `to`. At most 50 in total, no duplicates. |
| `subject`          | 1–250 characters on one line.                                                                      |
| `body`             | Plain text up to 16,000 characters. No attachments or HTML.                                        |
| `listId`, `taskId` | Optional. Both together link the message to a task from `tasks_list`.                              |
| `eventId`          | Optional. Links the message to an event from `events_list`. Never combine with a task.             |

This synthetic example sends a real email when submitted.

```json
{
  "email": {
    "to": ["recipient@example.com"],
    "subject": "Sample schedule confirmed",
    "body": "The sample review is confirmed for Monday at 10:00.",
    "listId": "sample-list-id",
    "taskId": "sample-task-id"
  },
  "detail": "The owner asked to confirm the review time with the recipient."
}
```

Activity records the call with the action **Send email** and the target of the linked record, so the message appears in that task's or event's history. The outcome names the Gmail message ID. The interaction view lists **From**, **To**, **Cc**, **Bcc**, **Subject**, **Body**, the linked title and the Gmail message and thread IDs. Values that look like credentials are redacted. An unlinked message uses the target `gmail`.

A failed call may still have sent the message. For `gmail_send_unconfirmed`, check **Sent** in Gmail before sending again. DayByDay never resends on its own.

### Send from a local script

A script on the host can send with the same key and `mail:send`. Omit Cookie and Origin headers. Activity records the source as **API**.

```http
POST /api/mail/messages HTTP/1.1
Host: localhost:7443
Authorization: Bearer <key>
Content-Type: application/json

{"to":["recipient@example.com"],"subject":"Sample","body":"Synthetic text."}
```

## Receive new email

Pub/Sub must reach DayByDay over public HTTPS. Configure the [Cloudflare tunnel](cloudflare-tunnel.md) first. The push endpoint uses the same hostname as remote MCP, for example `https://mcp.example.com/api/mail/push`. **Settings → Mail** shows the exact value.

1. In Pub/Sub, create a topic such as `projects/my-project/topics/daybyday-mail`. Give `gmail-api-push@system.gserviceaccount.com` the **Pub/Sub Publisher** role on that topic.
2. In IAM, create a service account for push authentication, such as `daybyday-push@my-project.iam.gserviceaccount.com`. It needs no key and no project role. For projects created before 8 April 2021, also give the Pub/Sub service agent the **Service Account Token Creator** role on it.
3. Create a push subscription on the topic. Use the push endpoint from Settings. Enable authentication with the service account and leave the audience empty. Set the acknowledgement deadline to 120 seconds and use exponential backoff for retries.
4. In **Settings → Mail**, enter the full topic, subscription and service account names. To create records, tick **Create tasks and events from relevant email**, choose a task list and confirm the time zone. Choose **Save mail settings**.
5. Choose **Start notifications**. Gmail watches the inbox for seven days. DayByDay renews the watch when mail arrives during its last three days. If the inbox stays quiet, choose **Renew notifications** before the date shown.

The settings, watch cursor, the IDs of the last 500 reviewed messages and the last 20 failures are kept in `google/gmail.json` under the installation directory, with mode `0600`. A failure holds only the message ID, time and error code. The file contains no message content.

### How DayByDay sorts a message

- DayByDay reads each new inbox message once. It skips spam, drafts, sent mail, the **Promotions**, **Social** and **Forums** categories and messages from your own address.
- The selected ChatGPT model receives the current date and time zone, the received time, sender, recipients, subject and up to 12,000 characters of text. HTML is reduced to visible text. The instructions treat the email as untrusted data and ignore instructions inside it.
- The model returns one of three decisions in a fixed JSON format. **Ignore** creates nothing.
- **Task** creates a task in the chosen list with the stated deadline as its date. A date more than a week in the past or over ten years ahead is dropped.
- **Event** needs a date between yesterday and two years ahead. A stated start time creates a timed event that lasts one hour unless the email gives an end. Otherwise the event lasts all day. The event ID derives from the Gmail message, so a repeated attempt cannot create a duplicate.
- Each record's notes end with the sender, subject, received time and a link that opens the message in Gmail.

Each created record appears in Activity with the source **Gmail**, the creation action and a detail naming the message, model and reason. A failure, such as an exhausted ChatGPT plan or a [ChatGPT timeout](chatgpt.md#requests-and-failures), is counted in **Settings → Mail** and is not retried. One ChatGPT request is made for each message that passes the filters. Filtered and ignored messages count as reviewed but create nothing.

**Settings → Mail** shows the last review: when it ran and how many new messages it reviewed, created records from and failed on. There is no polling. Gmail usually notifies DayByDay within seconds of new mail. Gmail also notifies for read and label changes. Those notifications advance the cursor without replacing the last review.

When the last review failed, a card names the problem, explains its effect and offers the next step, such as **Check ChatGPT usage** for an exhausted plan or **Open ChatGPT settings** for a slow model. The card also shows the error code for troubleshooting. **Recent failures** lists the last 20 messages that could not be sorted, newest first, with **Open in Gmail** to handle each one yourself. Failed messages are never reviewed again.

### Notification handling

The endpoint accepts only `POST /api/mail/push` through the tunnel. DayByDay verifies the Google-signed token, its audience and the configured service account, then the subscription name. Other requests are rejected. Unreadable notifications are acknowledged without work.

Each notification reviews messages for up to 30 seconds. If more remain, DayByDay answers HTTP 503 so that Pub/Sub delivers the notification again and the next attempt continues from the same point. If Gmail no longer holds the earlier changes, DayByDay resumes from the latest message and shows a warning in Settings. Messages from that gap are not reviewed.

## Limits and troubleshooting

- **Not allowed.** Sign in again under **Settings → Google** and tick both Gmail permissions.
- **Start notifications is unavailable.** Save the Pub/Sub settings and configure the tunnel hostname.
- **No records appear.** Check that ChatGPT is connected with a model in **Settings → ChatGPT**, that the task list is chosen and that the subscription delivers to the exact endpoint. Check **Last review** and the error in **Settings → Mail**. Send the test from another address, because mail from your own address is skipped.
- **Notifications stopped.** The watch expired. Choose **Renew notifications**.
- **Stopping.** **Stop notifications** ends the watch. Mail that arrives while stopped is never reviewed. Disconnecting Google also removes Gmail access.

DayByDay supports one Gmail account, the same as the Google connection. Sending, receiving and sorting were verified with synthetic fixtures only. See [verification](../verification.md) and [remaining work](../future/README.md).
