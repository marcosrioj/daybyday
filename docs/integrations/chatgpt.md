# ChatGPT with a personal plan

The integration runs as a standalone test on your computer. The local app has no persistent ChatGPT connection and the application has no inference worker. The CLI can list models and request a suggested order for two synthetic tasks. It never reads your tasks.

## Design and evidence

The reference revision and the latest GitHub revision of `marcosrioj/mrpresetsbuilder2` both resolved to `82ee55de1e1a12f3c081005c8fcc979818953eb3` during the review. The review used the files below as read-only references. The local `mrpresets` project is a separate codebase.

| Source | Reference implementation | DayByDay choice | Purpose and automated test |
|---|---|---|---|
| docs/ARCHITECTURE.md, OPENAI.md, packages/adapters/chatgpt-auth.ts | Temporary callback, state, nonce, PKCE, tokenSet | Short-lived CLI on the host, secrets in memory | Prevent identity substitution and replay. `AuthorizationTests` |
| packages/adapters/chatgpt-models.ts | parseChatgptModels | Discover capabilities for the account. No fallback model | Block unrecognized capabilities. `CatalogDoesNotGuessCapabilities` |
| packages/adapters/chatgpt-response.ts, provider.ts | Reserve the attempt first, check the terminal event and validate the response | Responses API with minimal input and a typed result | Reject partial output. `TerminalOnlyAcceptsPermutationOfKnownIds` |
| docs/OPERATIONS.md, STORAGE.md, packages/adapters/jobs.ts, apps/worker/process.ts | Leases, fencing, checkpoints and handling abandoned requests | Protect receipts, avoid replaying uncertain calls and exclude credentials from restores | Prevent duplicate charges. `LostOrRejectedInferenceCannotReplay` and `EncryptedProfileSurvivesRestartWithoutKeepingGrant` |

## Test your account on the host

Registration and testing use the interactive .NET CLI outside Docker. The CLI leaves the local app and vault alone. Its local HTTP listener accepts one authorization response. Docker publishes no callback port. There is no remote endpoint or background inference service. The commands are the same on Linux and macOS.

### Register and check access

1. Install the SDK specified in [global.json](../../global.json). Check your internet connection and system browser. Check for `/usr/bin/xdg-open` on Linux or `/usr/bin/open` on macOS. Complete local DayByDay setup first. Use the same `DAY_HOME` for every test on this machine. Keep it separate from installations on other machines.
2. From the repository root, run `dotnet run --project dotnet/DayByDay.Tools.Integrations -- chatgpt check`. On first use, choose a unique passphrase of at least 16 characters for the local registration. Keep it separate from the vault passphrase and save it in your password manager.
3. [Dynamic registration for eligible local use](https://developers.openai.com/siwc/token-sharing-open-source/sign-in) takes place on the OpenAI site. The CLI starts a listener at `http://127.0.0.1:1455/auth/callback` before opening the browser. It uses `dynamic_agent_client` and the name DayByDay on first use. Later requests use the client ID issued for the chosen account and workspace. The installation reuses its opaque `ext_agent_host_id`. Each attempt has a fresh state, nonce and PKCE S256 challenge and expires in four minutes.
4. Confirm the account, workspace and permissions in the browser. The scopes `openid profile email` identify the account. The [personal plan flow](https://developers.openai.com/siwc/token-sharing-open-source) also requests `offline_access resource.invoke chatgpt.tokens.use.direct`. Identity alone does not authorize inference. Before querying the catalogue, the CLI checks the JWT using OpenAI's JWKS, validates the RS256 signature, issuer, audience, lifetime and nonce, and verifies the account binding. It uses no API key or credentials from other applications.
5. Return to the terminal. The command lists authorized models and the highest recognized fixed reasoning effort in each model's metadata. Unknown effort levels block selection for a test. The `check` command makes no inference request. The CLI binds one account per installation and keeps tokens in process memory only. At the end of the session it attempts to [revoke the refresh token](https://developers.openai.com/siwc/token-sharing-open-source/profiles-and-sessions) if issued. There is no automatic refresh.

The encrypted file `$DAY_HOME/providers/registration` holds only the installation UUID, the registration binding and the last receipt. The CLI uses Argon2id with 64 MiB, three iterations, one lane and a random salt, followed by AES-256-GCM. The directory uses mode `0700`, the file uses mode `0600` and the CLI takes an exclusive lock. Leave this directory out of the recovery kit and any machine migration. If you lose the passphrase, you cannot recover the registration or local receipt. Check account usage before starting a new registration.

### Review the receipt and request a suggestion

Run `dotnet run --project dotnet/DayByDay.Tools.Integrations -- chatgpt status` to check the latest local receipt without opening a browser.

**The suggestion test can consume ChatGPT quota or credits.** Run `dotnet run --project dotnet/DayByDay.Tools.Integrations -- chatgpt suggest` only when you intend to make a request. Review the receipt, select an eligible model by number, inspect the two synthetic tasks and type `YES` to proceed. The only result is an ordering of the two IDs. The CLI limits each registration to one attempt per UTC day, including attempts with an uncertain outcome. A new registration does not carry over that limit. Maximum reasoning effort may consume more quota.

Check [ChatGPT usage](https://chatgpt.com/#settings/Usage). An interrupted response can consume quota without producing a usable result. Before sending, the CLI records a request ID, a revision and a conservative outcome. For `outcome_unknown` or `cancelled_outcome_unknown`, avoid automatic retries. Inspect the receipt with `status`. Each new attempt requires an explicit decision. The CLI does not switch to Platform billing, resume a remote stream or submit an inference request on reconnection.

## Limits and troubleshooting

The CLI uses the [Responses API and official model catalogue](https://developers.openai.com/siwc/token-sharing-open-source/models-and-inference) with a personal plan token, `stream: true`, `store: false` and an input array. It omits tools and background fields and follows the [flow restrictions](https://developers.openai.com/siwc/token-sharing-open-source/preview-limitations). It reads at most 2 MiB of server-sent events into memory. It accepts only `response.completed` with a complete result containing a single JSON property and both known IDs exactly once. It never displays or reuses partial text. The test instructions and schema use version `synthetic-plan-v1`. No model is preselected.

- For `callback_unavailable`, check port 1455 and stop only recognized processes. For `consent_denied`, wait for the account owner to decide whether to try again. For `invalid_identity` and `wrong_account`, check the registration and account. Never paste callbacks into chats, tickets or logs.
- For `plan_disabled`, check usage permissions, eligibility, workspace policy and ChatGPT consent. For `quota`, review the app and plan limits. See [error handling and recovery](https://developers.openai.com/siwc/token-sharing-open-source/errors-and-recovery). Usage may incur costs.
- To disconnect, close the process and remove DayByDay access in ChatGPT connection settings. Revoke access manually if the CLI cannot confirm revocation. Deleting the local file loses the receipt and registration binding while leaving provider access intact.

Run `dotnet test tests/DayByDay.Tools.Test.Integrations -c Release` to check the loopback callback, port collisions, replay, signatures, nonces, effort selection, encrypted receipts, partial responses, quota handling and refusal fixtures. These tests use synthetic data. No live sign-in or generation took place. Remaining work includes model selection and budgets per routine, multiple accounts, real data integration, configurable retention, a worker and a durable history of all attempts.
