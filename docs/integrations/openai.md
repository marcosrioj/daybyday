# OpenAI

DayByDay asks OpenAI whether each [incoming Gmail message](gmail.md#how-daybyday-sorts-a-message) needs a task, an event or nothing. There are two ways to reach OpenAI. Choose one under **Settings → OpenAI**:

| Connection          | Credential                                                                           | Billing                                                          |
| ------------------- | ------------------------------------------------------------------------------------ | ---------------------------------------------------------------- |
| **ChatGPT plan**    | [Sign in with ChatGPT](chatgpt.md#connect-chatgpt-to-the-app)                        | Your ChatGPT plan's allowance for apps. There is no API bill.    |
| **OpenAI Platform** | An API key you create on the [OpenAI Platform](https://platform.openai.com/api-keys) | Credit on the Platform account that owns the key, at API prices. |

Both send the same request: the [Responses API](https://platform.openai.com/docs/api-reference/responses) at `https://api.openai.com/v1/responses` with `stream: true`, `store: false`, a strict JSON schema, the chosen model and the chosen reasoning level. Only the credential, the model list and the failure codes differ. Each connection keeps its own model, so you can switch back and forth without choosing again.

## Choose the connection

1. Open **Settings → OpenAI**. The **Connection** switch marks the connection **In use**, and the line below it names the model in use or what is missing.
2. Select **ChatGPT plan** or **OpenAI Platform** to open its panel. Selecting a panel changes nothing yet.
3. Connect it: sign in with ChatGPT, or save an API key as described below.
4. Under **Model**, choose a model and a reasoning level, then choose **Use ChatGPT plan** or **Use OpenAI Platform**. Saving selects that connection for every later request. When the panel is already in use, the button reads **Save model**. A compatible reasoning level carries over when you change models. Otherwise the plan uses its lowest available level and the Platform uses **Model default**.

Installations from before this setting keep using the ChatGPT plan and the model saved for it.

## Use the OpenAI Platform

1. On the [OpenAI Platform](https://platform.openai.com/), add credit to the account.
2. Create a separate project for DayByDay. Under [Limits](https://platform.openai.com/settings/organization/limits), set a monthly budget for that project and a notification threshold. Keep only the credit you are prepared to spend: prepaid credit is the firm upper bound.
3. Under [API keys](https://platform.openai.com/api-keys), create a secret key for that project. A **Restricted** key needs read access to the model list and write access to the Responses API. DayByDay uses no other endpoint.
4. In **Settings → OpenAI → OpenAI Platform**, paste the key into **API key** and choose **Save key**. DayByDay first lists the project's models with the key. A key that OpenAI refuses is never saved.
5. Under **Model**, choose a model and a reasoning level, then **Use OpenAI Platform** or **Save model** if already in use.

The model list shows text models of the key's project that accept a strict JSON schema, newest first. It leaves out audio, realtime, transcription, speech, image, embedding, search, moderation and dated snapshot models, as well as families older than GPT-4o. The Platform list does not say which reasoning levels a model accepts. Reasoning families such as `gpt-5` and `o3` offer every fixed level, and **Model default** leaves the choice to the model. Saving sends one short request with the chosen pair, so a level the model does not accept fails with `openai_model_invalid` and nothing changes. That request uses a few tokens of credit.

Settings shows only the last four characters of the key and the date it was saved. The key never returns to the browser or appears in logs. **Replace key** checks and saves a new key and keeps the chosen model. **Remove key** deletes the local copy and keeps the model. If the Platform is in use, sorting stops with `openai_key_required` until you add a key or use the ChatGPT plan. Revoke the key on the Platform as well when you no longer need it.

## Members

A [member](../security/multi-user.md) uses the OpenAI Platform with their own API key. Their key and model choice are private to them, billed to their OpenAI account and kept encrypted in the database (see [Storage and access](#storage-and-access)). Signing in with the ChatGPT plan stays the owner's, because it uses the owner's plan through a loopback callback on this computer: a member's attempt to connect, disconnect or pick it answers `owner_only` (403), and their status never shows the owner's sign-in. With no key a member gets `openai_key_required`. Removing a member deletes their saved key and model, and does not revoke the key at OpenAI. A PostgreSQL dump restored on a computer without the vault key (`user-grants.key`) cannot open the row: the member's status shows no key, requests answer `openai_key_required` and they enter the key and choose the model again.

## Requests and failures

DayByDay reads at most 2 MiB of events and accepts only `response.completed` with a single JSON object. A response that is lost, partial or slower than 45 seconds is never retried, because it may already count against the plan or credit. Large models at high reasoning levels can reach the time limit. Sorting email needs neither, so a small model at a low level is faster and cheaper.

| Code                                         | Connection | Action                                                                                                           |
| -------------------------------------------- | ---------- | ---------------------------------------------------------------------------------------------------------------- |
| `openai_model_required`                      | Both       | Choose a model for the connection in use.                                                                        |
| `openai_model_invalid`                       | Both       | The model or level is not offered or not accepted. Choose another one.                                           |
| `openai_timeout`                             | Both       | Choose a smaller model or a lower reasoning level.                                                               |
| `openai_outcome_unknown`, `openai_failed`    | Both       | OpenAI did not confirm a result. Review the message in Gmail.                                                    |
| `openai_incomplete`, `openai_invalid_output` | Both       | The answer did not match the schema. Review the message in Gmail.                                                |
| `openai_unavailable`                         | Both       | OpenAI did not answer. Later mail is sorted normally.                                                            |
| `openai_rejected`                            | Both       | OpenAI rejected the request, for example for a withdrawn model. Choose a model again.                            |
| `openai_storage_unavailable`                 | Both       | DayByDay cannot read the `openai` folder. See [operations](../operations/README.md#daily-operation).             |
| `chatgpt_disconnected`, `chatgpt_reconnect`  | Plan       | Sign in with ChatGPT again.                                                                                      |
| `chatgpt_plan_disabled`                      | Plan       | Check plan eligibility, workspace policy and the consent given at sign-in.                                       |
| `chatgpt_quota`                              | Plan       | Wait for the plan limit to reset. Check [ChatGPT usage](https://chatgpt.com/#settings/Usage).                    |
| `openai_key_required`                        | Platform   | Add an API key, or use the ChatGPT plan.                                                                         |
| `openai_key_invalid`                         | Platform   | OpenAI refuses the key. Create a new one.                                                                        |
| `openai_key_denied`                          | Platform   | Allow the key to read models and write responses, and allow the model in its project.                            |
| `openai_quota`                               | Platform   | No credit left, the budget is reached or a rate limit applies. Check [usage](https://platform.openai.com/usage). |

Mail failures saved before this setting keep their `chatgpt_` codes, such as `chatgpt_timeout`. Settings explains them like their `openai_` equivalents.

## Storage and access

The owner's files live in the installation's `openai` folder, which uses mode `0700` and holds three files with mode `0600`, each replaced atomically:

| File            | Contents                                                                               |
| --------------- | -------------------------------------------------------------------------------------- |
| `chatgpt.json`  | ChatGPT registration, rotating tokens and the plan's model. See [ChatGPT](chatgpt.md). |
| `platform.json` | The Platform API key in plaintext, the date it was saved and the Platform's model.     |
| `openai.json`   | The connection in use. Without it, DayByDay uses the ChatGPT plan.                     |

A member has no file there. Their Platform key, its model and the connection in use are one document sealed with AES-256-GCM in `security.openai_keys`, one row for each user, with the user ID and the purpose `openai-key` as associated data. The key is `user-grants.key`, the file that also protects members' Google grants. It is not in the database, so a dump alone does not reveal a key. The administrator of the computer holds both, so this protects a copied database and not the owner (see the [privacy statement](../security/privacy.md#what-the-owner-can-and-cannot-see)). The browser still receives only the last four characters. A backup carries a member's model choice and never the key.

A member who used the earlier private folder `openai/users/<id>` moves over without losing anything: their first read copies the two files into the vault, reads the row back and compares it, and only then deletes the files. If the vault cannot take the copy, the files stay and the request is answered from them as before. Nothing new is written to a plaintext file in that state: a save answers `openai_storage_unavailable` (503) until the vault works, and the next read then completes the move.

The installer moves the `chatgpt` folder of an earlier installation to `openai` on the next start. The host reads the folder from `DAY_OPENAI_DIR`, which Compose sets to `/run/openai`.

All [OpenAI routes](../backend/README.md#response-contracts), including model lists and status, require an owner session. Writes also require the exact origin, anti-forgery cookie and matching `X-CSRF` header. A machine key grants no access. Complete [ChatGPT sign-in](chatgpt.md#connect-chatgpt-to-the-app) on the installed computer.

## Tests

The [OpenAI tests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/OpenAi) use synthetic keys, tokens and models against a fake provider. They cover the plan sign-in, both model lists, the save check, the connection switch, key privacy, failure codes and removal. [MemberOpenAiKeyTests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/OpenAi/MemberOpenAiKeyTests.cs) runs a member's key against a disposable PostgreSQL: the row holds no plaintext, a copied payload does not open, the earlier folder moves and is deleted, a failing vault keeps the files, removal deletes the row and a dump without the vault key asks for a new key. The [settings browser test](../../apps/web/tests/mail-settings.spec.ts) covers both panels. No request was made to OpenAI with a real Platform key. See the [verification record](../verification.md).
