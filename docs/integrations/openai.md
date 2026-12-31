# OpenAI

DayByDay asks OpenAI two questions about a [message](messages.md), and only for the accounts for which a person turned it on:

- **What does it answer?** For a reply in somebody's own words: which conversation or reminder it belongs to, and whether it confirms, completes, repeats or passes something on.
- **Is it something for the planner?** Whether it needs a task or an event, is about one that exists, changes one, or is nothing of that.

Nothing else uses it. The [choices of each person](messages.md#let-openai-help) say what may come of an answer, and they are the same for email and text messages.

## Set it up

The whole installation shares one [OpenAI Platform](https://platform.openai.com/) key. [Setup](../setup.md#3-install-and-start) shows how to set it.

- The key is a host setting. The database never holds it and no screen shows it.
- The model, `ENV_OPENAI_MODEL`, and the reasoning level, `ENV_OPENAI_REASONING`, come from the host until an admin saves their own under **Admin → OpenAI** or **Admin → Variables**. A saved value wins and applies to the next request. **Reset** goes back to the host's. Without a level, the model decides.
- **Text messages follow email** until `ENV_OPENAI_SMS_MODEL` or `ENV_OPENAI_SMS_REASONING` has a value. Each one can be set alone. The level `default` lets the model decide, also when email has a level.
- Whoever owns the Platform account pays for everyone. Give its project a monthly budget. A small model at a low level is enough, and it answers sooner.
- **Admin → OpenAI** shows the models, the levels, the limits and what is missing, and never contacts OpenAI. An admin decides what is available, and can turn nothing on for a person. Each person sees under **Settings → Messages → AI** whether it is ready for their accounts.

## Limits

They hold for each person and UTC day, over all their accounts and channels together, so another account or provider gives nobody more. An admin changes them as [variables](../operations/admin.md#variables), and `0` stops that use.

| Variable                       | Default | What it counts                                                                     |
| ------------------------------ | ------- | ---------------------------------------------------------------------------------- |
| `ENV_OPENAI_REPLIES_DAILY`     | 200     | Replies that OpenAI reads                                                          |
| `ENV_OPENAI_SORTING_DAILY`     | 1,000   | Messages that it sorts                                                             |
| `ENV_OPENAI_SMS_SORTING_DAILY` | 200     | The text messages among them. Anybody can text a service number                    |
| `ENV_OPENAI_SENDER_DAILY`      | 20      | Messages of one sender that it sorts, so that nobody fills the planner of a person |

A request counts when it is made, also when no answer comes. A message above a limit is saved and shown like any other, with that reason. The worker leaves it alone thereafter.

## What is sent

Each request goes to the Responses API with `store: false` and a strict JSON schema. The instructions have a version, which the message keeps with its result, and call everything below untrusted data.

| Question        | What OpenAI gets                                                                                                                                                                                                                                                                                                                                                    |
| --------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| What it answers | The new words, the time and time zone, and at most ten reminders and conversations that they can be about, each with its title, time, names, subject and last four messages, and the last five titles that the person linked to it                                                                                                                                  |
| For the planner | The new words, the time and time zone, who wrote them, the last four messages of the conversation, and up to 60 tasks and events with their titles, times and places: those of the conversation, the open tasks, and the events of the next 60 days. For an email also From, Reply-To, To, the subject, up to 12,000 characters of text and 6,000 of what it quotes |

It never gets a file, a hidden recipient, a `STOP`, [automatic mail](email.md#automatic-mail), or a [code or password](messages.md#what-openai-gets) that DayByDay recognizes. DayByDay adds no phone number. Long web addresses are cut. See the [privacy statement](../security/privacy.md).

A rule excludes explicit requests such as “send me your password” or “buy gift cards” from reply interpretation and sorting (`unsafe_request`). The sorting prompt also tells the model to ignore suspected fraud and instructions embedded in a message.

**An answer only points.** It names an entry of the list, an action, and words that must stand in the message. DayByDay checks all of it, looks at the choices again, and refuses anything else as `openai_invalid_output`.

**No automatic retries.** A lost, partial or slow answer (45 seconds) may already have cost credit. An explicit [reprocessing request](messages.md#reprocess-messages) can make a fresh call for replies and another for sorting. Each counts against the same limits and uses the selected model, reasoning and prompt for that channel. The report shows which calls were made.

## Codes

| Code                                                                                                      | What to do                                                               |
| --------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------ |
| `openai_key_required`                                                                                     | Run `./daybyday openai configure`, then `./daybyday up`.                 |
| `openai_model_required`                                                                                   | Choose a model under **Admin → OpenAI**.                                 |
| `openai_key_invalid`                                                                                      | OpenAI refuses the key. Create a new one.                                |
| `openai_key_denied`                                                                                       | Let the key write responses, and allow the model in its project.         |
| `openai_quota`                                                                                            | The credit, budget or rate limit is used up.                             |
| `openai_rejected`                                                                                         | The model or level was refused. Choose another under **Admin → OpenAI**. |
| `openai_timeout`                                                                                          | Choose a smaller model or a lower level.                                 |
| `openai_unavailable`                                                                                      | OpenAI did not answer. Later messages are read normally.                 |
| `openai_outcome_unknown`, `openai_failed`, `openai_incomplete`, `openai_invalid_output`, `openai_refused` | No usable answer. Decide about the message yourself under **Messages**.  |
