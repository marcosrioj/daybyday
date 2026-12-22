# OpenAI

DayByDay asks OpenAI one question: does a [new email](mail.md#sort-new-email) need a task, an event or nothing? The whole installation shares one [OpenAI Platform](https://platform.openai.com/) key and one model. Nothing else uses it. [Setup](../setup.md#3-install-and-start) shows how to set the key.

- The key is a host setting. The database never holds it and no screen shows it.
- The model, `ENV_OPENAI_MODEL`, and the reasoning level, `ENV_OPENAI_REASONING`, come from the host until an admin saves their own under **Admin → OpenAI** or **Admin → Variables**. A saved value wins and applies to the next email. **Reset** goes back to the host's. Without a level, the model decides.
- Whoever owns the Platform account pays for everyone's mail. Give its project a monthly budget. A small model at a low level is enough.
- Every person sees in **Settings → Mail** whether sorting is ready. Admins see the model, the level and what is missing under **Admin → OpenAI**. That page never contacts OpenAI.
- Each request goes to the Responses API with `store: false` and a strict JSON schema. A lost, partial or slow answer (45 seconds) is never sent again, because it may already have cost credit.

| Code                                                                                                      | What to do                                                               |
| --------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------ |
| `openai_key_required`                                                                                     | Run `./daybyday openai configure`, then `./daybyday up`.                 |
| `openai_model_required`                                                                                   | Choose a model under **Admin → OpenAI**.                                 |
| `openai_key_invalid`                                                                                      | OpenAI refuses the key. Create a new one.                                |
| `openai_key_denied`                                                                                       | Let the key write responses, and allow the model in its project.         |
| `openai_quota`                                                                                            | The credit, budget or rate limit is used up.                             |
| `openai_rejected`                                                                                         | The model or level was refused. Choose another under **Admin → OpenAI**. |
| `openai_timeout`                                                                                          | Choose a smaller model or a lower level.                                 |
| `openai_unavailable`                                                                                      | OpenAI did not answer. Later mail is sorted normally.                    |
| `openai_outcome_unknown`, `openai_failed`, `openai_incomplete`, `openai_invalid_output`, `openai_refused` | No usable answer. Review the message in the mailbox.                     |

What is sent: the date, time zone and received time, From, Reply-To, To, subject and up to 12,000 characters of text. See the [privacy statement](../security/privacy.md).
