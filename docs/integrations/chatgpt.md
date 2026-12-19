# ChatGPT with a personal plan

The app can sign in with ChatGPT to [sort incoming Gmail](gmail.md#how-daybyday-sorts-a-message) with a model you choose. Requests use your ChatGPT plan, not Platform billing. A separate CLI experiment can list models and order two synthetic tasks. It never reads your tasks.

## Connect ChatGPT to the app

1. Open **Settings → ChatGPT** in a browser on the host computer and choose **Sign in with ChatGPT**.
2. [Dynamic registration](https://developers.openai.com/siwc/token-sharing-open-source/sign-in) takes place on the OpenAI site. The first attempt uses `dynamic_agent_client` and the name DayByDay. Later attempts use the client ID issued for the chosen account. The installation keeps one opaque `ext_agent_host_id`. Each attempt has a fresh state, nonce and PKCE S256 challenge and expires after five minutes.
3. Confirm the account, workspace and permissions. DayByDay requests `openid profile email offline_access resource.invoke chatgpt.tokens.use.direct` for the resource `https://api.openai.com/v1`.
4. ChatGPT returns to `http://127.0.0.1:1456/auth/callback`. The host accepts one matching callback for the attempt, checks the ID token signature, issuer, audience, lifetime and nonce, then returns the browser to Settings.
5. Under **Model**, choose one of the models your account lists and a reasoning level. The list comes from your account's catalogue in the order ChatGPT shows it. For the lowest cost, choose the smallest model and the lowest level. Changing accounts clears the choice.

Docker publishes port 1456 on `127.0.0.1` only. A browser on another device cannot complete sign-in. The CLI below uses port 1455, so both can run on the same computer.

The host keeps the registration, rotating tokens and model choice in `chatgpt/chatgpt.json` under the installation directory, with mode `0600`. The directory uses mode `0700`. Access tokens renew automatically while DayByDay uses them. Each renewal replaces the refresh token, and concurrent renewals wait for each other. Settings shows the date by which to sign in again if DayByDay stays unused. A refresh token rejected as expired, reused or revoked removes local access. Sign in again.

**Disconnect ChatGPT** asks OpenAI to revoke the refresh token through the published revocation endpoint, then removes local tokens either way. If revocation is not confirmed, also remove DayByDay in ChatGPT connection settings.

### Requests and failures

Each request uses the [Responses API](https://developers.openai.com/siwc/token-sharing-open-source/models-and-inference) with `stream: true`, `store: false`, a strict JSON schema and the selected reasoning level. DayByDay reads at most 2 MiB of events and accepts only `response.completed` with a single JSON object. A lost or partial response is reported as `chatgpt_outcome_unknown` and is never retried, because it may have used plan allowance. Quota errors such as `subscription_sharing_usage_limit_exceeded` appear as `chatgpt_quota`. A plan stream may arrive without a `Content-Type` header, so DayByDay reads its events and rejects only a different declared type. A response that takes longer than 45 seconds is reported as `chatgpt_timeout` and is also never retried. Large models at high reasoning levels can reach that limit. Sorting email needs neither, so a small model at a low level is faster and cheaper.

| Code                           | Action                                                                                        |
| ------------------------------ | --------------------------------------------------------------------------------------------- |
| `chatgpt_callback_unavailable` | Port 1456 is in use on the host. Close other sign-ins and try again.                          |
| `plan_disabled`                | Check plan eligibility, workspace policy and the consent given at sign-in.                    |
| `chatgpt_reconnect`            | Sign in again under **Settings → ChatGPT**.                                                   |
| `chatgpt_model_required`       | Choose a model under **Settings → ChatGPT**.                                                  |
| `chatgpt_quota`                | Wait for the plan limit to reset. Check [ChatGPT usage](https://chatgpt.com/#settings/Usage). |
| `chatgpt_timeout`              | Choose a smaller model or a lower reasoning level under **Settings → ChatGPT**.               |

## Test your account on the host

Registration and testing use the interactive .NET CLI outside Docker. The CLI leaves the local app unchanged and keeps its own registration. Its local HTTP listener accepts one authorization response on port 1455. There is no remote endpoint or background inference service. The commands are the same on Linux and macOS.

### Register and check access

1. Install the SDK specified in [global.json](../../global.json). Check your internet connection and system browser. Check for `/usr/bin/xdg-open` on Linux or `/usr/bin/open` on macOS. Complete local DayByDay setup first. Use the same `DAY_HOME` for every test on this machine. Keep it separate from installations on other machines.
2. From the repository root, run `dotnet run --project dotnet/DayByDay.Tools.Integrations -- chatgpt check`.
3. [Dynamic registration for eligible local use](https://developers.openai.com/siwc/token-sharing-open-source/sign-in) takes place on the OpenAI site. The CLI starts a listener at `http://127.0.0.1:1455/auth/callback` before opening the browser. It uses `dynamic_agent_client` and the name DayByDay on first use. Later requests use the client ID issued for the chosen account and workspace. The installation reuses its opaque `ext_agent_host_id`. Each attempt has a fresh state, nonce and PKCE S256 challenge and expires in four minutes.
4. Confirm the account, workspace and permissions in the browser. The scopes `openid profile email` identify the account. The [personal plan flow](https://developers.openai.com/siwc/token-sharing-open-source) also requests `offline_access resource.invoke chatgpt.tokens.use.direct`. Identity alone does not authorize inference. Before querying the catalogue, the CLI checks the JWT using OpenAI's JWKS, validates the RS256 signature, issuer, audience, lifetime and nonce, and verifies the account binding. It uses no API key or credentials from other applications.
5. Return to the terminal. The command lists authorized models and the highest recognized fixed reasoning effort in each model's metadata. Unknown effort levels block selection for a test. The `check` command makes no inference request. The CLI binds one account per installation and keeps tokens in process memory only. At the end of the session it attempts to [revoke the refresh token](https://developers.openai.com/siwc/token-sharing-open-source/profiles-and-sessions) if issued. There is no automatic refresh.

The local file `DAY_HOME/providers/registration.json` stores only the installation UUID, the registration binding and the last receipt in plaintext. The directory uses mode 0700 and the file mode 0600. Keep them private. Deleting the registration loses the receipt. Check account usage before starting a new one.

### Review the receipt and request a suggestion

Run `dotnet run --project dotnet/DayByDay.Tools.Integrations -- chatgpt status` to check the latest local receipt without opening a browser.

**The suggestion test can consume ChatGPT quota or credits.** Run `dotnet run --project dotnet/DayByDay.Tools.Integrations -- chatgpt suggest` only when you intend to make a request. Review the receipt, select an eligible model by number, inspect the two synthetic tasks and type `YES` to proceed. The only result is an ordering of the two IDs. The CLI limits each registration to one attempt per UTC day, including attempts with an uncertain outcome. A new registration does not carry over that limit. Maximum reasoning effort may consume more quota.

Check [ChatGPT usage](https://chatgpt.com/#settings/Usage). An interrupted response can consume quota without producing a usable result. Before sending, the CLI records a request ID, a revision and a conservative outcome. For `outcome_unknown` or `cancelled_outcome_unknown`, avoid automatic retries. Inspect the receipt with `status`. Each new attempt requires an explicit decision. The CLI does not switch to Platform billing, resume a remote stream or submit an inference request on reconnection.

## Limits and troubleshooting

The CLI uses the [Responses API and official model catalogue](https://developers.openai.com/siwc/token-sharing-open-source/models-and-inference) with a personal plan token, `stream: true`, `store: false` and an input array. It omits tools and background fields and follows the [flow restrictions](https://developers.openai.com/siwc/token-sharing-open-source/preview-limitations). It reads at most 2 MiB of server-sent events into memory. It accepts only `response.completed` with a complete result containing a single JSON property and both known IDs exactly once. It never displays or reuses partial text. The test instructions and schema use version `synthetic-plan-v1`. No model is preselected.

- For `callback_unavailable`, check port 1455 and stop only recognized processes. For `consent_denied`, wait for the account owner to decide whether to try again. For `invalid_identity` and `wrong_account`, check the registration and account. Never paste callbacks into chats, tickets or logs.
- For `plan_disabled`, check usage permissions, eligibility, workspace policy and ChatGPT consent. For `quota`, review the app and plan limits. See [error handling and recovery](https://developers.openai.com/siwc/token-sharing-open-source/errors-and-recovery). Usage may incur costs.
- To disconnect, close the process and remove DayByDay access in ChatGPT connection settings. Revoke access manually if the CLI cannot confirm revocation. Deleting the local file loses the receipt and registration binding while leaving provider access intact.

Run `dotnet test tests/DayByDay.Tools.Test.Integrations -c Release` to check the loopback callback, port collisions, replay, signatures, nonces, effort selection, private receipts, partial responses, quota handling and refusal fixtures. These tests use synthetic data. No live sign-in or generation took place. The CLI keeps the latest receipt for a single registration.

The app connection has its own [synthetic tests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/ChatGpt) for sign-in through the loopback callback, catalogue choice, strict requests, token rotation, terminal refresh errors and revocation. No live sign-in or request was made for the app either.
