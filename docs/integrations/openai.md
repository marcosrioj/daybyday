# OpenAI

DayByDay asks OpenAI three questions, and only for the people who turn each one on:

- Does a [new email](mail.md#sort-new-email) need a task, an event or nothing?
- What does a [text message in somebody's own words](sms.md#your-own-words-with-openai) answer?
- Does a [text message](sms.md#tasks-and-events-from-a-text) need a task or an event, or is it about one that exists?

Nothing else uses it. The whole installation shares one [OpenAI Platform](https://platform.openai.com/) key. [Setup](../setup.md#3-install-and-start) shows how to set it.

- The key is a host setting. The database never holds it and no screen shows it.
- The model, `ENV_OPENAI_MODEL`, and the reasoning level, `ENV_OPENAI_REASONING`, come from the host until an admin saves their own under **Admin → OpenAI** or **Admin → Variables**. A saved value wins and applies to the next request. **Reset** goes back to the host's. Without a level, the model decides.
- **Text messages follow email** until `ENV_OPENAI_SMS_MODEL` or `ENV_OPENAI_SMS_REASONING` has a value. Each one can be set alone. The level `default` lets the model decide, also when email has a level.
- Whoever owns the Platform account pays for everyone. Give its project a monthly budget. A small model at a low level is enough, and it answers a text message faster.
- Every person sees in **Settings → Mail** and in the SMS settings whether it is ready. Admins see the models, the levels and what is missing under **Admin → OpenAI**. That page never contacts OpenAI.
- Each request goes to the Responses API with `store: false` and a strict JSON schema. A lost, partial or slow answer (45 seconds) is never sent again, because it may already have cost credit.

| Code                                                                                                      | What to do                                                                         |
| --------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------- |
| `openai_key_required`                                                                                     | Run `./daybyday openai configure`, then `./daybyday up`.                           |
| `openai_model_required`                                                                                   | Choose a model under **Admin → OpenAI**.                                           |
| `openai_key_invalid`                                                                                      | OpenAI refuses the key. Create a new one.                                          |
| `openai_key_denied`                                                                                       | Let the key write responses, and allow the model in its project.                   |
| `openai_quota`                                                                                            | The credit, budget or rate limit is used up.                                       |
| `openai_rejected`                                                                                         | The model or level was refused. Choose another under **Admin → OpenAI**.           |
| `openai_timeout`                                                                                          | Choose a smaller model or a lower level.                                           |
| `openai_unavailable`                                                                                      | OpenAI did not answer. Later messages are read normally.                           |
| `openai_outcome_unknown`, `openai_failed`, `openai_incomplete`, `openai_invalid_output`, `openai_refused` | No usable answer. Review the email in the mailbox, or the text under **Messages**. |

What is sent for an email: the date, time zone and received time, From, Reply-To, To, subject and up to 12,000 characters of text. For a text message: the text, the time and time zone, and the reminders and conversations that it can be about, with titles, times, names, the last titles that the person linked and the last messages. To find a task or an event in it: the text, the time and time zone, the name of the writer, the last messages, and tasks and events with titles, times and places. A text of somebody else with a code to sign in is not sent. The instructions call all of it untrusted data. See the [privacy statement](../security/privacy.md).
