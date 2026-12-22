# OpenAI

DayByDay asks OpenAI whether each [incoming Gmail message](gmail.md#how-daybyday-sorts-a-message) needs a task, an event or nothing. The whole installation shares **one OpenAI Platform API key and one model**. The host's environment holds them. Nobody types a key into the browser, DayByDay stores no key in the database or on disk, and a member needs no key of their own. The owner pays for every request through that one Platform account.

The request is the [Responses API](https://platform.openai.com/docs/api-reference/responses) at `https://api.openai.com/v1/responses` with `stream: true`, `store: false`, a strict JSON schema, the configured model and, when set, the configured reasoning level. DayByDay uses no other OpenAI endpoint.

## Set the key and model

| Variable               | Required | Meaning                                                                               |
| ---------------------- | -------- | ------------------------------------------------------------------------------------- |
| `DAY_OPENAI_API_KEY`   | Yes      | The OpenAI Platform API key. It is never logged, returned or shown, not even in part. |
| `DAY_OPENAI_MODEL`     | Yes      | The model that answers every request, for example `gpt-5-mini`.                       |
| `DAY_OPENAI_REASONING` | No       | `none`, `minimal`, `low`, `medium`, `high`, `xhigh` or `max`. Empty uses the default. |

With the Docker installation, run this on the host computer, enter the key at the hidden prompt and then apply it:

```sh
./daybyday openai configure --model gpt-5-mini --reasoning low
./daybyday up
```

The command writes the three values to `DAY_HOME/day.env` (mode `0600`, outside the checkout). `./daybyday up` reads that file when it starts Compose and passes the values to the application as environment variables. The application container has no volume and keeps no copy. To change the model or level later, run the command again and restart with `./daybyday up`. To use a plain host, export the same variables before starting `DayByDay.Api.Host`.

These are bootstrap values for the host, so they are not Admin variables. A change needs a restart.

## Use the OpenAI Platform

1. On the [OpenAI Platform](https://platform.openai.com/), add credit to the account.
2. Create a separate project for DayByDay. Under [Limits](https://platform.openai.com/settings/organization/limits), set a monthly budget for that project and a notification threshold. Keep only the credit you are prepared to spend: prepaid credit is the firm upper bound.
3. Under [API keys](https://platform.openai.com/api-keys), create a secret key for that project. A **Restricted** key needs write access to the Responses API and nothing else.
4. Run `./daybyday openai configure` as above, then `./daybyday up`.
5. Open **Settings → OpenAI**. **Ready** shows the model and level. **Not ready** names what is missing.

DayByDay does not check the key or the model when it starts, and it never lists models. A model the project does not allow, or a reasoning level the model does not accept, fails the first request with `openai_rejected` or `openai_key_denied`. Sorting email needs neither a large model nor a high level, so a small model at a low level is faster and cheaper. Revoke the key on the Platform as well when you no longer need it.

## Settings → OpenAI

The tab is read-only. It reports the status from `GET /api/openai`, which only inspects the host's environment and never contacts OpenAI:

| Field     | Meaning                                                                                       |
| --------- | --------------------------------------------------------------------------------------------- |
| `ready`   | `true` when the key and a valid model and level are set.                                      |
| `problem` | `openai_key_required`, `openai_model_required` or `openai_reasoning_invalid` while not ready. |
| `model`   | The model name, or `null`.                                                                    |
| `effort`  | The reasoning level, or `null` for the model default.                                         |

The owner sees the variable names and links to the Platform's keys, limits and usage. A [member](../security/multi-user.md) sees only the status, because the owner's key serves everyone. Members may read the status. No route changes it: any other `/api/openai` path answers 404 to the owner and `owner_only` (403) to a member.

## Requests and failures

DayByDay reads at most 2 MiB of events and accepts only `response.completed` with a single JSON object. A response that is lost, partial or slower than 45 seconds is never retried, because it may already count against the credit.

| Code                                         | Action                                                                                                           |
| -------------------------------------------- | ---------------------------------------------------------------------------------------------------------------- |
| `openai_key_required`                        | Set `DAY_OPENAI_API_KEY` and restart.                                                                            |
| `openai_model_required`                      | Set `DAY_OPENAI_MODEL` and restart.                                                                              |
| `openai_reasoning_invalid`                   | Set `DAY_OPENAI_REASONING` to one of the listed levels, or clear it, and restart.                                |
| `openai_key_invalid`                         | OpenAI refuses the key. Create a new one.                                                                        |
| `openai_key_denied`                          | Allow the key to write responses, and allow the model in its project.                                            |
| `openai_quota`                               | No credit left, the budget is reached or a rate limit applies. Check [usage](https://platform.openai.com/usage). |
| `openai_rejected`                            | OpenAI rejected the request, for example for a withdrawn model or an unsupported level. Choose another one.      |
| `openai_timeout`                             | Choose a smaller model or a lower reasoning level.                                                               |
| `openai_outcome_unknown`, `openai_failed`    | OpenAI did not confirm a result. Review the message in Gmail.                                                    |
| `openai_incomplete`, `openai_invalid_output` | The answer did not match the schema. Review the message in Gmail.                                                |
| `openai_refused`                             | OpenAI declined to answer. Review the message in Gmail.                                                          |
| `openai_unavailable`                         | OpenAI did not answer. Later mail is sorted normally.                                                            |

## What is stored and sent

Nothing about OpenAI is stored by DayByDay: no key, no model choice and no token. [Backups](../operations/recovery.md#choose-a-backup) carry mail settings only. An archive made while OpenAI choices were part of the settings still restores, and its OpenAI section is read for shape and ignored. Removing a member deletes nothing about OpenAI, because they hold nothing.

For each message that passes the filters, DayByDay sends the current date, time zone, received time, From, Reply-To, To, subject and up to 12,000 characters of text. See [what leaves the installation](../security/README.md#what-remains-visible).

## Tests

The [OpenAI tests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/OpenAi) use a synthetic key and model against a fake provider. They cover the host settings, the status that never reveals the key, the request shape, the failure codes and the parsing of the answer. The [route table tests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Session/UserTests.cs) check that a member may read the status and nothing else. The [settings browser test](../../apps/web/tests/mail-settings.spec.ts) covers the ready and not-ready panels for the owner, and the [member scenario](../../apps/web/tests/users.spec.ts) covers a member's view. No request was made to OpenAI with a real Platform key. See the [verification record](../verification.md).
