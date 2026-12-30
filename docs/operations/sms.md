# Run text messages

This guide is for the admin of an installation that sends [text messages](../integrations/sms.md). [Setup](../setup.md#8-send-text-messages-optional) prepares Twilio and the host. Everything else happens under **Admin → SMS**, which shows counts, states and settings, and never a text, the number of a person or a credential.

## Turn it on in stages

Text messages are off after an installation. Turn on one thing at a time, and go on only when each check of the stage holds. [Export the database](recovery.md#export-the-database) before stage 2.

| Stage                         | Change under **Settings** on the page | Check before you go on                                                                                                                                                          |
| ----------------------------- | ------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| 1. Simulation                 | `ENV_SMS_MODE` = `simulation`         | [Every step below](#try-everything-in-simulation) works. No message leaves the computer                                                                                         |
| 2. Live, all kinds off        | `ENV_SMS_MODE` = `live`               | [Readiness](#readiness) has nothing missing. The real number is assigned to you. Your phone gets the code, and `HELP` and `STOP` from it are answered once                      |
| 3. Reminders                  | `ENV_SMS_LIVE_REMINDERS` on           | A reminder of a test task arrives at its time and becomes **Delivered**. The cost is near the estimate                                                                          |
| 4. Actions                    | `ENV_SMS_LIVE_ACTIONS` on             | `SNOOZE` repeats only the reminder, `DONE` completes the task, and a second `DONE` does nothing                                                                                 |
| 5. Other people               | `ENV_SMS_LIVE_PARTICIPANTS` on        | The [pilot with two phones](#pilot-with-two-phones), up to step 7                                                                                                               |
| 6. Answers                    | `ENV_SMS_LIVE_REPLIES` on             | The rest of the pilot. While this is off, an answer from the owner's phone stays a draft                                                                                        |
| 7. Without consent (optional) | `ENV_SMS_LIVE_RESPONSIBILITY` on      | You accept the risk described below. The phone of somebody who knows about the test, but has no recorded consent, gets exactly the approved text with your name and how to stop |

Live mode by itself sends only the codes that people ask for and the answers to `STOP` and `HELP`. [Whatever arrives](../integrations/sms.md#texts-from-anybody) already shows to the person who has the number. `ENV_SMS_USE_CASES` has to match what the registration covers, and a kind that is missing there is never sent, whatever its switch says.

**Stage 7 goes against the rules of the provider.** Twilio asks for the consent of every person who gets a message, and can filter the messages, block the number or close the account for all kinds of message. With this switch any user of the installation can text any Canadian mobile number [on their own responsibility](../integrations/sms.md#on-your-own-responsibility). Leave it off unless you can do without the number. Turning it off again holds what waits for these people.

**Reading by OpenAI is no stage.** Each person [chooses for their phone](../integrations/messages.md#let-openai-help) what it may do, and that needs a [key and a model](../integrations/openai.md). Try them in simulation first, which asks the real OpenAI too: two reminders at the same time, two people who wait, an appointment from somebody new, another time for it, and an advertisement.

Changing the mode cancels every message that waits. Conversations, consents and opt-outs stay, and simulated ones never mix with real ones.

### Try everything in simulation

1. Choose **Add number**, keep **Simulated**, give it a label and **Assign** it to yourself.
2. Under **Settings → Messages → SMS**, connect a fictional phone such as `+1 416 555 0123` with the code `246810`, turn on what is under **What you receive** and write your first and last name.
3. Turn on **Remind me by text** for a test task that starts soon.
4. On a test event choose **Text a person** and type a fictional number, such as `+1 514 555 0124`. Take the responsibility in the review. Then text another number, and record a consent for it instead.
5. Under **Simulation** on the SMS page, write as your phone, as each person and as somebody new: `DONE`, `SNOOZE`, `CONFIRM`, words of your own, `STOP`, `START` and `HELP`. Then block the new one and write again.
6. Try the [numbers that fail](../integrations/sms.md#simulation), then **Stop every message** and **Resume messages**.

Before stage 2, end the assignment of the simulated number. A person has one number at a time.

## Readiness

| Missing                                      | What to do                                                                                                                                              |
| -------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------- |
| The account ID and an API key, or the secret | Run `./daybyday twilio configure`, then `./daybyday up`                                                                                                 |
| A public address                             | Set up the [tunnel](../setup.md#5-open-it-to-other-devices-optional), then run `./daybyday tunnel check --sms`                                          |
| A name, or nothing held after a restore      | See [after a restore](#after-a-restore)                                                                                                                 |
| The service for one-time codes               | Set `ENV_SMS_VERIFY_SERVICE` to the `VA…` SID                                                                                                           |
| An active service number                     | **Add number**. DayByDay buys, changes and releases none at Twilio                                                                                      |
| A recorded registration                      | **Edit** the number. Choose **Approved** or **Not required** only with the provider's answer in hand, and say in **Proof** where it is                  |
| The opt-out answers                          | Text `STOP`, `START`, `HELP`, `ARRET`, `COMMENCER` and `AIDE` to the number from your own phone. Each gets one answer. Then tick the box under **Edit** |
| The budget of this month                     | Raise `ENV_SMS_BUDGET`, or wait for the next month                                                                                                      |
| Live mode                                    | Set `ENV_SMS_MODE` last                                                                                                                                 |

DayByDay cannot see a registration or the opt-out settings at Twilio. It believes what you record, so record only what you checked.

## Watch it

Look at **Admin → SMS** every day during the pilot, and once a week afterwards. Under **Costs**, the latest month with usage opens first. Expand an earlier month to compare estimates with confirmed charges.

| Look at                                        | Act when                                                                                                                                                                                                                                                                                        |
| ---------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Waiting to be sent**, **Oldest that is due** | The oldest is more than a few minutes old. Messages wait for quiet hours, a limit, the budget, a switch or a suspended number, and the person sees which under **Messages**                                                                                                                     |
| **Arrived, not read yet**                      | It does not go back to zero. Read the logs of `app`                                                                                                                                                                                                                                             |
| **Uncertain in the last week**                 | It grows. **Check with the provider** looks for answers that got lost. DayByDay never sends such a message again                                                                                                                                                                                |
| **Delivery problems of the last week**         | _Filtered_ or _not registered_: stop sending to people and ask Twilio. _Refused the access_: [renew the key](#renew-the-secrets). _Does not accept the service number_: compare the `PN…` and `MG…` SIDs. _Blocks_ or _out of reach_: ask the person                                            |
| **Costs**                                      | The month is over. Compare it with the invoice and use **Record an amount of an invoice** for carrier fees, received messages, numbers, codes and registration. Twilio gives only its own price of a sent message, so the rest stays an estimate until then. Update the prices when they change |

Costs are before tax and in one currency. Changing `ENV_SMS_CURRENCY` converts nothing, so change it only at the start of a month.

## Stop, or go back

Use the smallest step that is enough. A message that Twilio already took cannot be recalled.

| To stop                 | Do this                                                                                                            | What happens                                                                                                                                              |
| ----------------------- | ------------------------------------------------------------------------------------------------------------------ | --------------------------------------------------------------------------------------------------------------------------------------------------------- |
| One person              | **Suspend** on their number                                                                                        | Their messages wait until they are too late. What other people write still shows, and what they write from their own phone does nothing                   |
| One kind of message     | Turn its `ENV_SMS_LIVE_…` switch off                                                                               | Messages of that kind wait until they are too late                                                                                                        |
| Everything, at once     | **Stop every message**                                                                                             | Nothing new goes out within seconds, except the answer to `STOP` and `HELP`. Arriving texts are still read                                                |
| Text messages           | `ENV_SMS_MODE` = `disabled`                                                                                        | What waits is cancelled. An opt-out that arrives still counts                                                                                             |
| Any contact with Twilio | `./daybyday twilio remove`, `./daybyday up`, and delete the API key at Twilio                                      | Nothing can be sent, and what arrives is refused. Twilio still answers `STOP` itself and refuses that phone, so keep the messaging service and the number |
| This version            | Set the mode to `disabled`, then [go back](recovery.md#go-back-to-an-earlier-revision) with the export from before | The earlier version knows nothing about text messages. Everything saved after the export is lost, opt-outs too, so export again first and keep that file  |

To start again after **Stop every message**, choose **Resume messages**. What is still useful goes out, and the rest is **Expired**.

## Numbers

- **One number for each person, and one person for each number.** People with different names or businesses also need different messaging services. DayByDay never moves a number and never tries another one.
- **End assignment** closes the conversations and cancels what waits. The number then rests for `ENV_SMS_QUARANTINE_DAYS`, so that a late answer cannot reach the next person. The same happens when an account is removed.
- **Give back a number** in this order: end the assignment, set the status to **Retired**, which is final, and release it at Twilio. Released first, it could belong to somebody else while people still answer to it.
- **A number that changes hands** starts with nothing. If a person who wrote to the earlier user writes again, DayByDay keeps no text unless the new user texted that person too.

## After a restore

A database knows the name of its installation. When it starts in another one, **every message is held**, also email: what waited is cancelled, proved phones end, and nothing is sent. This keeps two installations from writing to the same people. Connected mailboxes are still read, when their accounts could be opened with the installation key.

1. Make sure that the earlier installation is stopped for good (`./daybyday down`), or remove its Twilio access.
2. Run `./daybyday twilio configure` and `./daybyday up`. Point the webhook at the new MCP hostname if it changed, and run `./daybyday tunnel check --sms`.
3. Choose **Let this installation send** under **Admin → SMS**. DayByDay first reads what Twilio received since the export, so that no opt-out is lost. When it cannot, nothing is released.
4. Each person connects their phone again.

A [backup in Settings](recovery.md#backups-in-settings) holds no message, phone, person or consent, only choices. After a person restores one, their reminders are planned again from the restored tasks and events, and what waited for a record that changed is cancelled.

**An empty database knows no opt-outs.** After `./setup.sh --recreate`, Twilio still refuses a phone that opted out from the same messaging service. Keep that service, and do not text people from an old list.

## Renew the secrets

- **API key.** Create a new [restricted key](../setup.md#in-the-twilio-console), run `./daybyday twilio configure` and `./daybyday up`, check that **Check with the provider** gives no error, then delete the old key at Twilio.
- **Auth token.** Create a secondary token at Twilio and promote it, which [ends the primary one](https://www.twilio.com/docs/iam/api/authtoken) at once. Then run the same two commands. Until they are done DayByDay refuses what Twilio sends, and finds it in Twilio's list within the hour.
- **After a leak,** choose **Stop every message** first. Then renew both, and look at the message log and the usage at Twilio.

## Pilot with two phones

The simulation proves the rules. Only real phones show what carriers do. Use two people who agreed, a test event with a neutral title, and the daytime. A is the account holder and B the invited person.

**Before**

- [ ] Twilio's written answer about the registration is recorded as proof, and readiness has nothing missing.
- [ ] A and B gave [written consent](../integrations/sms.md#with-their-consent). The originals are kept, with the date and the words.
- [ ] Both know that this is a test, that Twilio and the carriers can read the texts, and that their carrier may charge.
- [ ] Each owns the phone they use, in Canada and with different carriers. One reads French if you will text in French.
- [ ] `ENV_SMS_BUDGET` is low, such as 500 cents, and nobody else has a number.
- [ ] An export from today exists, and you have read [how to stop](#stop-or-go-back).

**During.** Write down the time, the state in DayByDay and what the phone showed. Turn on the switches of each [stage](#turn-it-on-in-stages) as you reach it.

| Step | Do this                                                                                                                                                                     | Expect                                                                                |
| ---- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------- |
| 1    | A connects the phone                                                                                                                                                        | One code, from the Verify service. No choice is on yet                                |
| 2    | A allows reminders and asks for one on a task that starts soon                                                                                                              | It arrives on time and becomes **Delivered**. It shows no title unless A allowed that |
| 3    | A answers `SNOOZE 5`, then `DONE` to the second reminder                                                                                                                    | The task keeps its time, comes back after 5 minutes and is then completed             |
| 4    | A sends `DONE` again                                                                                                                                                        | Nothing changes. It waits in **Messages**, and the phone gets one line about it       |
| 5    | A texts B's number from the test event, records the consent and approves the invitation                                                                                     | B gets exactly the approved text, with A's name and how to stop                       |
| 6    | B answers `CONFIRM`                                                                                                                                                         | A hears about it. The event stays as it is                                            |
| 7    | B writes `Could we do 3 pm?`                                                                                                                                                | A gets the question without B's number. The event stays as it is                      |
| 8    | A answers `3 pm works.` from the phone                                                                                                                                      | B gets these words after A's name, from the same number, and nothing about stopping   |
| 9    | Under **AI for this phone** A turns on Understand replies, Find the conversation and Act on my reminders, gets two reminders at the same time and writes which task is done | Only that task is completed, and the phone says which one                             |
| 10   | B switches the phone off, A sends a message, and B turns it on after 10 minutes                                                                                             | **Sent** first, then **Delivered**, once                                              |
| 11   | The admin stops every message, A sends one, and the admin resumes                                                                                                           | It waits, then arrives once                                                           |
| 12   | B texts `STOP`, or `ARRET` in French                                                                                                                                        | One answer. DayByDay then refuses to write to B                                       |
| 13   | B texts `START`                                                                                                                                                             | One answer. Nothing old arrives, and A cannot text B before a new written consent     |
| 14   | B texts `HELP`                                                                                                                                                              | One answer with the name and a contact                                                |
| 15   | A phone that A never texted writes to the number                                                                                                                            | It shows under **Messages** with its number, and A's phone stays quiet                |
| 16   | A turns on Sort messages and Suggest changes, and B texts another time for the event                                                                                        | The event stays as it is until A applies the change in DayByDay                       |
| 17   | Compare **Messages** and **Costs** with the message log at Twilio                                                                                                           | The same messages, states, segments and prices                                        |

**Stop the pilot** and choose **Stop every message** when a text reaches a wrong phone, arrives after a `STOP`, arrives twice, or does something that its writer did not mean.

**After.** Turn the `ENV_SMS_LIVE_…` switches off until the results were reviewed. Put them in the [verification record](../verification.md) without names, numbers or texts, and close what they answer in the [remaining work](../future/README.md).
