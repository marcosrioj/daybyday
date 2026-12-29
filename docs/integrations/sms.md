# Text messages

DayByDay can remind people of a task or an event by SMS and take their answer by text. People can also write to somebody about a task or an event, who confirms an appointment or asks about it from their own phone. A text of anybody else to the service number shows in DayByDay too. Everyone keeps their phone, carrier and number, and uses the messages app they have.

Messages go out from a **service number** that the installation rents at a provider, and answers come back to it. Twilio is the only provider today. This is a pilot for Canadian mobile numbers with plain SMS, and it is **off until an admin turns it on**.

| To                                    | Read                                                    |
| ------------------------------------- | ------------------------------------------------------- |
| Prepare Twilio and the host           | [Setup](../setup.md#8-send-text-messages-optional)      |
| Turn it on, turn it off, run a pilot  | [Run text messages](../operations/sms.md)               |
| Let an assistant read or write a text | [MCP](mcp.md#text-messages)                             |
| See what leaves and what is kept      | [Privacy](../security/privacy.md), in **Text messages** |

You write first about a task or an event of yours, and [whoever texts your service number](#texts-from-anybody) shows under **Messages**, whatever it is about. A conversation can be about [several tasks and events](#the-tasks-and-events-of-a-conversation), or about none. There is no marketing, no group and no picture, and DayByDay puts no link in a text. It sees only what is sent to the service number, and never the contacts, calls or other messages of a phone, such as those in WhatsApp.

## Connect your phone

1. Open **Settings → Integrations → SMS**. The page shows whether messages are ready, the service number, what reaches DayByDay and what it can cost.
2. Enter a Canadian mobile number and agree to one message with a code. DayByDay checks the area code, because other countries share +1. The code works for 10 minutes, with 5 tries and 3 messages.
3. Choose what you receive. The code proves that the phone is yours and agrees to nothing else, so every choice starts off:

   | Choice                                       | What it allows                                                                                                |
   | -------------------------------------------- | ------------------------------------------------------------------------------------------------------------- |
   | Text me reminders                            | A text before each task or event where you turn on **Remind me by text**                                      |
   | Let me act by replying                       | [Answers](#answer-by-text) from this phone, to a reminder and to a person                                     |
   | Tell me when people I text confirm or ask    | A text about each of their answers                                                                            |
   | Show titles, names and questions in my texts | Without it a text says only "a task" or "an event" and when                                                   |
   | Let OpenAI read the replies                  | [Your own words](#your-own-words-with-openai), and those of the people you text                               |
   | Let OpenAI add tasks and events              | A place in your planner for [the texts that arrive](#tasks-and-events-from-a-text). It needs the choice above |

4. Set your time zone, quiet hours, how long before a reminder comes, and the time that stands for a date without one. To text other people, also write your first and last name.

A change counts at once. A text that still waits is cancelled, or written again without what you turned off.

You can pause the texts to your phone, or disconnect it. Replacing the number needs a sign-in from the last 10 minutes and a new code. The earlier phone then stops working: its choices are withdrawn and what waited for it is cancelled. Disconnecting also cancels what waits for the people you text.

## Reminders

Turn on **Remind me by text** on a task or an event. For a repeating event, open one date first.

- The time and the words always come from the record as it is when the text goes out. A task's own reminder times come first, then your usual time before the start. When you move the record the reminder moves with it, and when you complete or delete it the reminder ends.
- Times follow the clock of your zone, also when daylight-saving time starts or ends.
- A reminder in your quiet hours goes out after them when it still helps, else before them, else not at all.
- What was already over when you asked is not announced.

## Answer by text

Just reply. No message carries a code.

| Text                  | From                | Effect                                                                                                                            |
| --------------------- | ------------------- | --------------------------------------------------------------------------------------------------------------------------------- |
| `DONE`                | You                 | Completes the task of the last reminder, if it is a simple one: it does not repeat, has no open step and is not read-only         |
| `SNOOZE`, `SNOOZE 45` | You                 | Repeats the last reminder in 30 minutes, or in 5 to 1,440. The deadline or the event does not move                                |
| Other words           | You                 | Go to the person who waits for your answer. When nobody does, they can become [a task or an event](#tasks-and-events-from-a-text) |
| `CONFIRM`             | The person invited  | Confirms the appointment for that person only                                                                                     |
| Other words           | The person you text | Wait in the conversation, and come to your phone when you chose that                                                              |
| Other words           | Anybody else        | Wait in [a conversation of their own](#texts-from-anybody). Your phone stays quiet                                                |
| `STOP`, `ARRET`       | Anyone              | Ends every message from the service at once                                                                                       |
| `START`, `COMMENCER`  | Anyone              | Lifts the opt-out. Nothing is sent before a [new agreement](#consent-and-opting-out)                                              |
| `HELP`, `AIDE`        | Anyone              | Says who writes and how to stop, at most once an hour                                                                             |

`FAIT`, `RAPPEL` and `CONFIRMER` do the same in French. `CANCEL` is one of the words that opt out and cancels no appointment.

- **It has to be certain what you answer.** `DONE` and `SNOOZE` answer the last reminder. When others came within the hour before it, only one of them may still be open, and `DONE` looks only at simple tasks when there is one. Your other words go to a person only when nobody else waits for you and nothing came to your phone after their message. A text that starts with `SNOOZE` never goes to a person.
- **In doubt nothing happens.** Your text waits in **Messages** with the reason, and your phone gets one line about it.
- **You have 72 hours** to answer a message from your phone. Later you answer in DayByDay.
- **People write as they like.** Their words go to the conversation in which you wrote to them last. `CONFIRM` counts only for the date and time that they were told last, and only when no other appointment waits for it.
- **What people write never changes a record.** It is no command, also when it looks like one. When you allow it, OpenAI can add a task or [suggest a change](#tasks-and-events-from-a-text), and you decide about the change.

### Your own words with OpenAI

With **Let OpenAI read the replies** you can write "paid it", "again in two hours" or "tell Sam that 3 pm works", also when several people wait. The people you text can confirm in their own words, and an answer finds the right one of several conversations.

- OpenAI gets the text, the time, and the reminders and conversations that it can be about: at most ten, with their titles, times, names and last four messages. The last five titles that you linked to a conversation help to tell it from another one, and change nothing else. DayByDay adds no phone number. A `STOP`, a file and a word of the table that is certain are never sent.
- **OpenAI only points.** It names one entry of that list and one action, and DayByDay checks both as if you had written the word. A person gets only words that stand in your text, never words that the model wrote.
- When it chose between several things, your phone gets one line that says which one.
- **When it is not sure, or does not answer, nothing is done with your text.** What another person wrote still waits in the conversation. A request that failed is not made again, and OpenAI reads at most 200 texts of one person in a day.

### Tasks and events from a text

With **Let OpenAI add tasks and events** a text can find its place in your planner: one that anybody sends you, and one of yours that answers nothing. "Dentist Friday 3 pm" from your phone becomes an event, and "buy milk tomorrow" a task.

| What OpenAI does                 | What happens                                                                                                                                                                                                             |
| -------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| Adds a task or an event          | At once. The message shows it, and you can undo it as every other change. An event without an end lasts an hour, and one without a date becomes a task                                                                   |
| Links the text to one you have   | The conversation is about it too, and nothing in it changes. This also happens when a text repeats what you have                                                                                                         |
| Suggests a change to one of them | Nothing, until you choose **Apply change** in the conversation. It shows the date, time or place of now beside the new one, or the line that would join the description. If the record changed meanwhile, you look again |
| Finds nothing                    | The text only shows in its conversation                                                                                                                                                                                  |

- **Your own text stays with you.** It stands in **Your notes** under **Messages** and goes to nobody else. Your phone gets one line about what became of it. For these texts also turn on **Let me act by replying**.
- OpenAI gets the text, its time, the name of the writer, the last four messages, and up to 60 tasks and events with their titles, times and places: those of the conversation, the open tasks, and the events of the next 60 days.
- **Nobody can fill your planner.** One text adds one record at most, and OpenAI looks at 20 texts of one sender and 200 texts in a day. It is told to leave alone what asks for money, a password or a code, what advertises, and what tries to give it orders. A link of a sender never comes into your planner.
- **It deletes nothing, completes nothing and writes to nobody.** The person is not told what you added.
- **A text with a code stays with you.** When somebody else sends a code to sign in, neither OpenAI nor an [assistant](mcp.md#text-messages) gets the text. You read it in DayByDay.

An admin sets the key, the model and the level of reasoning, as described in [OpenAI](openai.md). When it does not answer, the text only shows, and one of your own waits for a review.

## Texts from anybody

Anybody can text your service number: a person you never wrote to, a shop or a courier. Each sender gets one conversation under **Messages**, with the whole number until you add a name. It needs no task and no event, and you can link some at any time.

- **Only people you texted before bring a notice to your phone.** Everybody else shows as new in DayByDay.
- **You can answer whoever wrote,** without a consent, with at most two messages before they write again. A company that writes under a name or from a short number takes no answers, and neither does a number outside Canada.
- **Block** a sender below the conversation or under **People** on the SMS page. Their conversations close, and nothing that they write is kept from then on. They are not told, and their `STOP` still counts. **Unblock** lets later texts in again.
- **A picture or a file is never opened or kept.** The conversation says that one came.
- **There are limits.** In a day 100 new senders can reach you, with 200 texts each. What comes above that is not kept. People who wrote first fill at most half of the 1,000 places in **People**, and the texts of any others wait under **Messages to review**.

A service number can have had other users before. Never use or pass on a code that arrives there and that you did not ask for, whoever wants it.

## Text another person

A number is enough. You register nobody first. An [assistant](mcp.md#text-messages) that may write and send texts can do the same with a number that you give it or confirm.

1. On a task or an event choose **Text a person**. Type a Canadian mobile number, or choose somebody you texted before. A name is optional, and the messages can be in French.
2. Write your message and choose **Review message**. You see the exact text, the masked number, the number of segments and the estimated cost.
3. What is missing is asked there: your first and last name, and what allows a message to this person. That is [your own responsibility](#on-your-own-responsibility), accepted once for everybody, or [their consent](#with-their-consent).
4. Choose **Send now**. Nothing is sent before you approve that text.

**These messages are yours. Each one starts with your first and last name, and none names DayByDay.** Only the texts to your own phone say DayByDay. When Twilio answers a `STOP` or `HELP` itself, the words are those that an admin [wrote there](../setup.md#in-the-twilio-console).

**Messages** then shows the conversations, the last changed first, with the person, their tasks and events, search, unread marks, the state of each message and what to review. What the person writes also comes to your phone when you chose that, and you can answer it there. The two phones never mix: your number is not shown to the person, and a notice on your phone names them or the end of their number.

One approval sends one message with exactly the approved words. If the record, the person or the text changes first, you review it again. An answer from your own phone is its own approval. Between 9 pm and 8 am in your time zone nothing goes to other people, except as an answer within an hour of their own message.

A conversation ends 30 days after the last of its appointments or its last message, whichever is later. You can close it earlier. What the person writes afterwards starts a new one.

**People** on the SMS page fills itself with the numbers you used and those that wrote to you, so that an answer finds its conversation and a no is respected. There you can add a name, change the number or the language, record a consent, and block or remove somebody. A number leaves the list with its last conversation, unless that person agreed to your messages or you blocked them.

### The tasks and events of a conversation

One conversation can be about several tasks and events: the one with which it began, if there was one, and up to 20 more. You link them from either side. Each check is saved at once, and nothing is sent to the person.

- **In a conversation** choose **Link a task or event**. DayByDay offers the tasks that changed last and the next events, and a search finds open and completed tasks and the events of 62 days before and after today.
- **On a task or an event** choose **Link a conversation**, and find it by a name, a title or a word of a message.
- **While you write.** When you text a person again about something else, you choose between a new conversation and going on in one that you already have. Going on links the task or event to it. From a record that is linked already, the message goes on there by itself, once the first one of that conversation went out.

A conversation names its tasks in green and its events in blue, with the title and the time that they have now, and each name opens its record. On the other side, **Text messages** on a task or an event lists its conversations, five on a page until you choose more.

- **The first one stays the subject.** The invitation, the date and time in a message and a `CONFIRM` are about the task or event with which the conversation began, and it cannot be unlinked. A conversation that somebody else began has no first one, so every link can go again. A link changes no message that you already approved, and an answer means the same as before.
- **When you delete the first one,** a conversation that had begun goes on about the oldest one that is linked. A deleted task or event leaves the others and is back when you undo that.
- **Reminders to your own phone** stay with their one task or event. One date of a repeating event can be linked, and the whole series cannot.

### On your own responsibility

You can text a number that you found, such as the one in a job posting, without the agreement of the person. **This goes against the rules of the provider,** which asks for consent for every number and can block the service number or the account. In live mode it is off until an admin turns on `ENV_SMS_LIVE_RESPONSIBILITY`, and you alone answer for what you send. You accept these words once:

I text people on my own responsibility, also when they did not agree to it. I can say where I found each number, and nothing there refuses messages. I write only about a task or an event of mine, I advertise nothing, and I stop when they ask. I know that the provider’s rules ask for their consent and that it can block the service number or the account.

DayByDay records when you accept them and when you end that on the SMS page. They hold for every number you text, and another service number asks for them again. The person reads, for example:

`Dana Rivers: Is the position still open? Reply STOP to opt out.`

Only the first message to a phone says how to stop. The next ones hold your name and your words.

Compared with a person who agreed:

- **You write the message yourself.** It speaks of no appointment.
- **After two messages you wait for an answer.**
- **A no is final.** After a `STOP`, or a refusal that you recorded, your responsibility does not count for that phone. Only the person's own new agreement in writing does.
- **Their agreement is worth more.** Record it when you get it, and the next message goes out on their consent.

### With their consent

Get their agreement **in writing** and record it under **Consent**: on a form, by email or by another message. An entry in an address book, or a spoken yes, is not enough. The page fills in your name.

The words in English:

I agree that [your name] texts me about our appointments and shared tasks: invitations, reminders and answers to my questions. The texts come from a service number. I can end them at any time by replying STOP. Message charges may apply.

The words in French:

J’accepte que [votre nom] m’envoie des textos au sujet de nos rendez-vous et de nos tâches communes : invitations, rappels et réponses à mes questions. Ils proviennent d’un numéro de service. Je peux y mettre fin en tout temps en répondant ARRET. Des frais de messagerie peuvent s’appliquer.

Your first message then invites the person to the appointment, and they can confirm it:

`Dana Rivers: your appointment: Tue, Jan 5, 3:00 pm (Vancouver). Bring a hat. Reply CONFIRM, or write your question. Reply STOP to opt out.`

## Consent and opting out

- **Each consent stands alone.** DayByDay keeps who agreed, to which sender and purpose, how, when and to which version of the words. Proving a phone is not consent, and one purpose never includes another.
- **Someone who writes first** is not a subscriber. Their question allows the answer in that exchange only.
- **An opt-out comes before everything else.** It counts at once, also while messages are off, stopped or over budget. It covers every number of the same messaging service and cancels what waits. The person gets one confirmation, from the provider or from DayByDay and never from both. A clear request in other words, such as "please stop texting me", counts too.
- **`START` only lifts the opt-out.** You choose again in your settings, and a person you text has to agree again in writing after their opt-out. What was cancelled is never sent later.
- **Withdrawing is as easy as asking.** Record it when somebody tells you in person or on the phone. Removing a person from the list ends their consent, and a `STOP` still holds.

## States

| State      | Meaning                                                                                             |
| ---------- | --------------------------------------------------------------------------------------------------- |
| Draft      | It waits for your approval                                                                          |
| Pending    | DayByDay has not given it to the provider yet. The page says why it waits                           |
| Accepted   | The provider took it                                                                                |
| Sent       | The carrier has it. Nothing says yet that it arrived                                                |
| Delivered  | The carrier reports that it reached the phone. Nobody can know whether it was read                  |
| Failed     | It did not reach the phone, with the reason                                                         |
| Expired    | It could not go out in time, so it was not sent                                                     |
| Suppressed | It was held back, because the person opted out or nothing allows it any more                        |
| Unknown    | The answer of the provider was lost. DayByDay looks it up and never sends it again                  |
| Cancelled  | It was not sent, because the record, the phone or a choice changed first, or you blocked the person |

A text cannot be taken back once it is sent.

## Limits and costs

An admin sets the limits as [variables](../operations/admin.md#text-messages). By default 30 messages go out for one person in a day and 10 to one phone. **A day of these limits is a UTC day.** Codes have limits of their own: 5 a day for each account and for each phone, 10 an hour from one network address, and 15 tries an hour. A monthly budget stops everything but opt-outs and their confirmation.

- A segment holds 160 characters, or 153 in a longer text. One character outside the GSM alphabet, such as an emoji, [lowers that](https://www.twilio.com/docs/glossary/what-sms-character-limit) to 70 and 67 for the whole text. A message has at most 6 segments, and DayByDay counts the final text with the name and the words about stopping.
- An estimate adds the provider's price and the highest carrier fee for each segment. The prices are variables and not a tariff: an admin copies them from the provider's list.
- The provider's own price replaces its part of the estimate when it arrives in the same currency. Carrier fees, rent, verifications and registration stay estimates until an admin records the amount of the invoice. **Admin → SMS** shows each of them apart.
- People can pay their own carrier for each text, as for any other.

## How a message travels

1. Everything to send is an order in the database with a key that exists once, so the same reminder or approval never makes a second one.
2. A worker claims the order. Just before it asks the provider it reads again: the switches, the account, the consent and any opt-out, the record and its date, the phone, quiet hours, limits and budget.
3. It saves the attempt with a random reference first, and asks the provider once. The reference is the last part of the address where the provider reports the state.
4. A request that the provider certainly did not take, such as an HTTP 429, is tried again up to 5 times with growing pauses. After a timeout or a crash the state is unknown, and the message is looked up at the provider.
5. Reports can come twice, late, out of order or before the answer to the request. Each one is kept once and a state never goes back. Two different ends are looked up.

Messages that arrive are saved once by their ID, before the provider gets its answer. A worker reads them afterwards, one at a time for each person. Every hour DayByDay compares the provider's list with its own to find any that got lost. When that has not worked for 24 hours nothing more is sent, because an opt-out could be missing.

The provider reaches two exact addresses on the [MCP hostname](../security/README.md) and nothing else: `POST /api/sms/inbound` and `POST /api/sms/status/{32 hexadecimal characters}`. Both need the provider's signature over the public address and every field.

## Simulation

With `ENV_SMS_MODE` set to `simulation` everything works and no message leaves the computer, not even a code. Only [OpenAI](#your-own-words-with-openai) is the real one, for the people who let it read. Phones are the fictional numbers from 555-0100 to 555-0199 in any Canadian area code, and the code is always `246810`. The SMS page lets you write as your phone, as a person on your list or as somebody new. The last digits of a number show a problem:

| Number ends in | What happens                                      |
| -------------- | ------------------------------------------------- |
| 90             | The number does not exist                         |
| 91             | The person opted out at the provider              |
| 92             | The provider is busy at first                     |
| 93, 94         | The phone is off, or the carrier filters the text |
| 95, 96         | The answer is lost: found later, or never found   |
| 97             | No report arrives, so the message stays sent      |

Live mode refuses these numbers. Changing the mode cancels what waits, and a phone or a number of one mode never works in another.

## Before live use

Checked on December 28, 2026. This is what the sources say and not legal advice. Whoever runs the installation decides, and has to look again before live use.

| Subject         | What the source says                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                               | What DayByDay does, and what is left to you                                                                                                                                                                                                                                           |
| --------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Kind of traffic | Twilio counts all messages through its API as [application-to-person](https://www.twilio.com/en-us/legal/messaging-policy), also when a person wrote them. Consent is needed for each sender, recipient and subject, with proof. The policy names no exception for a published number. The first message says how to stop                                                                                                                                                                                                                                                                                                                                                                                                                                                                                          | You write first only about a task or an event, and whoever wrote first gets answers. It keeps the consents and adds the sender and `STOP`. You collect the consent and keep the originals. Texting [without it](#on-your-own-responsibility) is off by default, and the risk is yours |
| Canada          | Twilio's [Canadian guidelines](https://www.twilio.com/en-us/guidelines/ca/sms) support local numbers in both directions, warn of strict filtering by carriers, recommend short codes or verified toll-free numbers for application traffic and ask for `HELP` and `STOP` in the local language                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                     | It uses one local number for each account and answers in English and French. It answers `HELP`, and its messages name only `STOP`. Expect some filtering                                                                                                                              |
| Registration    | Twilio's [A2P 10DLC](https://www.twilio.com/docs/messaging/compliance/a2p-10dlc) registration is about messages to the United States. The Twilio pages read here name none for local numbers inside Canada, and in December 2026 its support wrote that none is needed for appointment messages to people who agreed. [Other](https://help.gohighlevel.com/support/solutions/articles/155000004915) [providers](https://talk-q.com/sms-messaging-regulation-in-canada) say that new Canadian numbers need one                                                                                                                                                                                                                                                                                                      | It sends nothing from a number before an admin records its registration as approved or not required, with the proof. **Ask Twilio in writing** which one applies to your numbers                                                                                                      |
| Law             | Canada's anti-spam law covers [commercial text messages](https://ised-isde.canada.ca/site/canada-anti-spam-legislation/en/node/7). It asks for consent, for the name and mailing address of the sender and for a way to stop. A number that a person published can imply consent when nothing there refuses messages and yours concerns their work. The sender has to [prove where and when they found it](https://www.bennettjones.com/Blogs-Section/CRTC-Assesses-Conspicuous-Publication-Basis-of-Implied-Consent-in-CASL-Enforcement-Decision), and a [directory of somebody else](https://www.torys.com/en/our-latest-thinking/publications/2020/06/fca-confirms-casl-is-constitutional-but-limits-business-communications-exemption) may not be enough. The text of the law could not be read for this check | It names the sender and says how to stop in the first message, and keeps the consents. It does not ask where you found a number, so note that in the task. It adds no address, so write yours in a commercial message. Ask a lawyer about your use                                    |
| Content         | Twilio [collects and checks](https://www.twilio.com/en-us/legal/service-country-specific-terms/us-cad-sms-content-monitoring-collection) the content of messages with the United States and Canada, and customers have to tell people                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                              | The privacy statement and the SMS page say so. Tell the people you text                                                                                                                                                                                                               |
| Numbers         | Rotating or spreading traffic over numbers to escape filters is [forbidden](https://www.twilio.com/en-us/legal/messaging-policy)                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                   | Each message names its one number, and no other is ever tried                                                                                                                                                                                                                         |

## Errors

| Code                                              | What to do                                                                                                                                                                                                          |
| ------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `sms_disabled`, `sms_stopped`, `sms_not_ready`    | Text messages are off, stopped or not set up. An admin sees why under **Admin → SMS**                                                                                                                               |
| `sms_number_required`                             | An admin has to assign a service number to this person                                                                                                                                                              |
| `sms_key_required`                                | [Create the encryption key](../security/encryption.md) first                                                                                                                                                        |
| `sms_phone_required`, `sms_participant_missing`   | Connect a phone, or choose a person or type a number                                                                                                                                                                |
| `sms_number_invalid`                              | Use a Canadian mobile number with its area code. In simulation use a fictional one                                                                                                                                  |
| `sms_own_number`                                  | This is your own phone. Text somebody else                                                                                                                                                                          |
| `sms_participant_limit`, `sms_draft_limit`        | The list or the drafts are full. Remove a person or send or delete a draft                                                                                                                                          |
| `sms_limit`, `sms_budget`                         | Wait `details.retryAfterSeconds`, or for the next month or a higher budget                                                                                                                                          |
| `sms_sign_in_again`                               | Sign in again, then replace the phone within 10 minutes                                                                                                                                                             |
| `sms_blocked`, with `details.reason`              | Your full name, a consent or your responsibility is missing, the person said no, takes no answers or has not answered two messages, you blocked them, the conversation is closed, or an occurrence has to be chosen |
| `sms_suggestion_closed`, `sms_item_missing`       | You already decided about this change. The task or event was deleted, so undo that or dismiss the change                                                                                                            |
| `sms_first_item`, `sms_link_limit`                | The conversation began with this task or event, or 20 more are linked. Unlink another one                                                                                                                           |
| `sms_own_conversation`, `sms_occurrence_required` | Reminders to your own phone cannot be linked. Of a repeating event choose one date                                                                                                                                  |
| `sms_responsibility_off`                          | An admin has not turned on texting people who did not agree                                                                                                                                                         |
| `sms_approval_required`, `sms_approval_changed`   | Review the message as it is now and approve that text                                                                                                                                                               |
| `sms_draft_sent`, `revision_conflict`             | It was sent or changed meanwhile. Read it again                                                                                                                                                                     |
| `sms_provider_unavailable`                        | The provider did not answer. Try again later                                                                                                                                                                        |

## Add another provider

[ISmsProvider](../../dotnet/DayByDay.Sms.Business.Message/Provider/ISmsProvider.cs) sends, looks up and lists messages, [IPhoneVerifier](../../dotnet/DayByDay.Sms.Business.Message/Provider/IPhoneVerifier.cs) proves a phone, [ISmsSignals](../../dotnet/DayByDay.Sms.Business.Message/Provider/ISmsSignals.cs) reads what the provider reports and [ISmsSetup](../../dotnet/DayByDay.Sms.Business.Message/Provider/ISmsSetup.cs) says what the host has. Twilio's names, formats and SDK stay in [Twilio](../../dotnet/DayByDay.Sms.Business.Message/Twilio), and the [simulator](../../dotnet/DayByDay.Sms.Business.Message/Simulation/SimulatedSms.cs) implements the same interfaces. The rules, the database and the pages know only the interfaces. A send has to say whether the provider took the message, certainly did not, or whether nobody knows.
