import { useEffect, useState, type FormEvent } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Bot, ExternalLink, KeyRound, Save, Trash2, Unplug } from "lucide-react";
import { toast } from "sonner";
import { ApiFailure, message } from "../../platform/api";
import {
  chatGptCallback,
  chatGptSignInUrl,
  effortLabel,
  openAiProviders,
  platformKeyShape,
  platformLinks,
  providerLabel,
  type OpenAiProvider,
} from "../../platform/openai";
import { useLocale } from "../../providers/preferences";
import { localOrigin, onHost } from "../../shared/constants/app";
import { useSession, useWrite } from "../../providers/session";
import { useRoute } from "../../shared/lib/route";
import type { OpenAiModel, OpenAiStatus } from "../../shared/types/contracts";
import { ContextHint, Dialog, State } from "../../shared/ui/controls";
import { Field } from "../../shared/ui/form-fields";
import { stillReviewing } from "./settings-route";

const failures = new Map([
  ["expired", "The sign-in expired. Try again."],
  ["consent_denied", "ChatGPT sign-in was cancelled."],
  ["invalid_grant", "ChatGPT did not confirm the sign-in. Try again."],
  ["invalid_identity", "DayByDay could not verify the ChatGPT account. Try again."],
  ["exchange_failed", "ChatGPT could not complete the sign-in. Try again later."],
  [
    "callback_unavailable",
    "Port 1456 is unavailable on this computer. Close other sign-ins and try again.",
  ],
  ["plan_disabled", "This account did not allow DayByDay to use the ChatGPT plan."],
  ["storage", "OpenAI settings are unavailable. Check the OpenAI folder on the host computer."],
]);

const asProvider = (value: string): OpenAiProvider =>
  value === "platform" ? "platform" : "chatgpt";

function saved(status: OpenAiStatus, provider: OpenAiProvider) {
  const source = provider === "platform" ? status.platform : status.chatGpt;
  return { model: source.model, effort: source.effort };
}

function describe(model: string | null, effort: string | null) {
  return model ? model + (effort ? " · " + effortLabel(effort) : "") : "";
}

// Both connections save a model the same way. Saving also selects the connection.
function ModelChoice({ provider, status }: { provider: OpenAiProvider; status: OpenAiStatus }) {
  const { api } = useSession();
  const { write, busy, error } = useWrite();
  const current = saved(status, provider);
  const active = status.provider === provider;
  const platform = provider === "platform";
  const models = useQuery({
    queryKey: ["openai-models", provider],
    queryFn: ({ signal }) => api.openAiModels(provider, signal),
    staleTime: 300_000,
  });
  const [model, setModel] = useState(current.model ?? "");
  const [effort, setEffort] = useState(current.effort ?? "");
  const choice: OpenAiModel | undefined = models.data?.find((item) => item.id === model);
  useEffect(() => {
    // A plan model with levels needs one; default to its lowest. A Platform model may keep its default.
    if (!choice || (platform && effort === "") || choice.efforts.includes(effort)) return;
    setEffort(platform ? "" : (choice.efforts[0] ?? ""));
  }, [choice, effort, platform]);
  const changed = model !== (current.model ?? "") || effort !== (current.effort ?? "");
  return (
    <State pending={models.isPending} error={models.isError} retry={models.refetch}>
      {models.data && (
        <form
          className="stack"
          onSubmit={(event) => {
            event.preventDefault();
            if (!choice) return;
            void write(() => api.saveOpenAi({ provider, model, effort: effort || null }));
          }}
        >
          <div className="grid">
            <Field
              label="Model"
              description={
                platform
                  ? "Text models this key's project can use, newest first."
                  : "Models available to this ChatGPT account, in the order ChatGPT lists them."
              }
            >
              <select value={model} disabled={busy} onChange={(e) => setModel(e.target.value)}>
                <option value="">Choose a model</option>
                {models.data.map((item) => (
                  <option key={item.id} value={item.id}>
                    {item.title}
                  </option>
                ))}
              </select>
            </Field>
            <Field
              label="Reasoning"
              description={
                platform
                  ? "Lower levels respond faster and cost less. Model default uses the model's own level."
                  : "Lower levels respond faster and use less of your plan. Higher levels may sort unclear email better."
              }
            >
              <select
                value={effort}
                disabled={busy || !choice?.efforts.length}
                onChange={(e) => setEffort(e.target.value)}
              >
                {(platform || !choice?.efforts.length) && <option value="">Model default</option>}
                {choice?.efforts.map((level) => (
                  <option key={level} value={level}>
                    {effortLabel(level)}
                  </option>
                ))}
              </select>
            </Field>
          </div>
          <ContextHint>
            {platform
              ? "OpenAI does not list which reasoning levels each model accepts, so saving sends one short request to check the choice. "
              : ""}
            For the lowest cost, choose the smallest model and the lowest reasoning level. Each
            incoming email that passes the inbox filters uses one request.
          </ContextHint>
          {error && <p role="alert">{error}</p>}
          <div className="actions">
            <button
              className="primary"
              type="submit"
              disabled={busy || !choice || (active && !changed)}
            >
              <Save />
              {active ? "Save model" : "Use " + providerLabel(provider)}
            </button>
          </div>
        </form>
      )}
    </State>
  );
}

function ModelSection({ provider, status }: { provider: OpenAiProvider; status: OpenAiStatus }) {
  const current = saved(status, provider);
  return (
    <section className="panel stack" aria-label={providerLabel(provider) + " model"}>
      <h2>Model</h2>
      {current.model ? (
        <p>Current: {describe(current.model, current.effort)}</p>
      ) : (
        <p role="status">Choose a model before DayByDay can sort incoming email.</p>
      )}
      <ModelChoice
        key={(current.model ?? "") + (current.effort ?? "") + status.provider}
        provider={provider}
        status={status}
      />
    </section>
  );
}

function ChatGptPanel({ status }: { status: OpenAiStatus }) {
  const local = onHost();
  const { api } = useSession();
  const { intl } = useLocale();
  const queries = useQueryClient();
  const { write, busy, error } = useWrite();
  const { path, navigate } = useRoute();
  const plan = status.chatGpt;
  const confirming =
    !import.meta.env.DEV && plan.connected && path.length === 2 && path[1] === "disconnect";
  const close = () => navigate(["openai"], true);
  function connect() {
    if (import.meta.env.DEV || !local) return;
    void write(
      async () => chatGptSignInUrl(await api.connectChatGpt()),
      (url) => {
        void queries.invalidateQueries({ queryKey: ["openai"] });
        location.assign(url);
      },
      false,
    );
  }
  function disconnect() {
    if (!confirming || busy || !stillReviewing("openai", "disconnect")) return;
    close();
    void write(
      () => api.disconnectChatGpt(),
      (revoked) => {
        if (revoked) toast.success("ChatGPT disconnected.");
        else
          toast.warning(
            "ChatGPT disconnected locally. OpenAI did not confirm revocation. Remove DayByDay in ChatGPT connection settings.",
            { duration: Infinity },
          );
      },
      false,
    );
  }
  return (
    <>
      <section className="panel stack" aria-label="ChatGPT plan">
        <div className="between">
          <div>
            <h2>ChatGPT plan</h2>
            <p>{plan.email || "Sign in with your ChatGPT account to use your plan."}</p>
          </div>
          <span className={plan.connected && plan.planEnabled ? "badge green" : "badge"}>
            {plan.connected ? (plan.planEnabled ? "Connected" : "No plan access") : "Disconnected"}
          </span>
        </div>
        <p>Requests count against your ChatGPT plan's allowance for apps. There is no API bill.</p>
        {plan.signIn === "pending" && <p role="status">Waiting for ChatGPT sign-in…</p>}
        {plan.signInError && (
          <p role="alert">
            {failures.get(plan.signInError) ?? "ChatGPT could not connect. Try again."}
          </p>
        )}
        {plan.connected && plan.renewByUtc && (
          <ContextHint>
            Access renews while DayByDay uses it. Sign in again if it stays unused until{" "}
            {intl.formatDate(plan.renewByUtc, { dateStyle: "medium" })}.
          </ContextHint>
        )}
        {import.meta.env.DEV ? (
          <ContextHint>
            The demo uses sample data. Connect ChatGPT on the installed app.
          </ContextHint>
        ) : (
          <>
            <div className="actions">
              {local && (
                <button className="primary" disabled={busy} onClick={connect}>
                  <Bot />
                  {plan.connected ? "Sign in again" : "Sign in with ChatGPT"}
                </button>
              )}
              {plan.connected && (
                <button
                  className="danger"
                  disabled={busy}
                  onClick={() => navigate(["openai", "disconnect"])}
                >
                  <Unplug />
                  Disconnect ChatGPT
                </button>
              )}
            </div>
            <ContextHint>
              To sign in, open {localOrigin}/ on the host computer and choose Settings → OpenAI.
              ChatGPT returns to {chatGptCallback} on that computer.
            </ContextHint>
          </>
        )}
        {error && <p role="alert">{error}</p>}
      </section>
      {plan.connected && plan.planEnabled && <ModelSection provider="chatgpt" status={status} />}
      {confirming && (
        <Dialog title="Disconnect ChatGPT" close={close}>
          <p>
            DayByDay will ask OpenAI to revoke access and remove the local tokens even if revocation
            is unconfirmed. If the ChatGPT plan is in use, incoming email is no longer sorted until
            you sign in again or use the OpenAI Platform. Existing tasks and events remain.
          </p>
          <div className="actions mt-5">
            <button data-focus onClick={close}>
              Cancel
            </button>
            <button className="danger" disabled={busy} onClick={disconnect}>
              Confirm disconnection
            </button>
          </div>
        </Dialog>
      )}
    </>
  );
}

function PlatformPanel({ status }: { status: OpenAiStatus }) {
  const { api } = useSession();
  const { intl } = useLocale();
  const { write, busy, error } = useWrite();
  const { path, navigate } = useRoute();
  const platform = status.platform;
  const [replacing, setReplacing] = useState(false);
  const [key, setKey] = useState("");
  const confirming =
    !import.meta.env.DEV && platform.connected && path.length === 2 && path[1] === "remove-key";
  const close = () => navigate(["openai"], true);
  const value = key.trim();
  const shaped = platformKeyShape.test(value);
  function save(event: FormEvent) {
    event.preventDefault();
    if (!shaped) return;
    void write(
      () => api.savePlatformKey({ key: value }),
      () => {
        setKey("");
        setReplacing(false);
      },
    );
  }
  function remove() {
    if (!confirming || busy || !stillReviewing("openai", "remove-key")) return;
    close();
    void write(() => api.removePlatformKey());
  }
  const keyForm = (
    <form className="stack" onSubmit={save}>
      <Field
        label="API key"
        description="DayByDay checks the key with OpenAI, stores it only on this computer and never shows it again."
      >
        <input
          type="password"
          value={key}
          disabled={busy}
          autoComplete="off"
          spellCheck={false}
          placeholder="sk-…"
          onChange={(e) => setKey(e.target.value)}
        />
      </Field>
      {value && !shaped && (
        <p role="status">An OpenAI API key starts with sk- and has no spaces.</p>
      )}
      <div className="actions">
        <button className="primary" type="submit" disabled={busy || !shaped}>
          <KeyRound />
          Save key
        </button>
        {replacing && (
          <button
            type="button"
            disabled={busy}
            onClick={() => {
              setKey("");
              setReplacing(false);
            }}
          >
            Cancel
          </button>
        )}
      </div>
    </form>
  );
  return (
    <>
      <section className="panel stack" aria-label="OpenAI Platform">
        <div className="between">
          <div>
            <h2>OpenAI Platform</h2>
            <p>
              {platform.connected
                ? "Key ending in " + platform.keyHint
                : "Add an API key from your OpenAI Platform account."}
            </p>
          </div>
          <span className={platform.connected ? "badge green" : "badge"}>
            {platform.connected ? "Key saved" : "No key"}
          </span>
        </div>
        <p>
          Requests are billed to the Platform account that owns the key, at API prices. They do not
          use a ChatGPT plan.
        </p>
        <ContextHint>
          Create a key for a separate project and set a monthly budget for that project. A
          restricted key needs to read models and write responses.
        </ContextHint>
        <div className="actions">
          <a
            className="provider-link"
            href={platformLinks.keys}
            target="_blank"
            rel="noopener noreferrer"
          >
            API keys <ExternalLink aria-hidden />
          </a>
          <a
            className="provider-link"
            href={platformLinks.limits}
            target="_blank"
            rel="noopener noreferrer"
          >
            Limits <ExternalLink aria-hidden />
          </a>
          <a
            className="provider-link"
            href={platformLinks.usage}
            target="_blank"
            rel="noopener noreferrer"
          >
            Usage <ExternalLink aria-hidden />
          </a>
        </div>
        {platform.connected && platform.savedUtc && (
          <p>Saved {intl.formatDate(platform.savedUtc, { dateStyle: "medium" })}.</p>
        )}
        {import.meta.env.DEV ? (
          <ContextHint>The demo uses sample data. Add a key on the installed app.</ContextHint>
        ) : platform.connected && !replacing ? (
          <div className="actions">
            <button disabled={busy} onClick={() => setReplacing(true)}>
              <KeyRound />
              Replace key
            </button>
            <button
              className="danger"
              disabled={busy}
              onClick={() => navigate(["openai", "remove-key"])}
            >
              <Trash2 />
              Remove key
            </button>
          </div>
        ) : (
          keyForm
        )}
        {error && <p role="alert">{error}</p>}
      </section>
      {platform.connected && <ModelSection provider="platform" status={status} />}
      {confirming && (
        <Dialog title="Remove API key" close={close}>
          <p>
            DayByDay deletes its copy of the key. If the OpenAI Platform is in use, incoming email
            is no longer sorted until you add a key or use the ChatGPT plan. Revoke the key on the
            OpenAI Platform as well if you no longer need it.
          </p>
          <div className="actions mt-5">
            <button data-focus onClick={close}>
              Cancel
            </button>
            <button className="danger" disabled={busy} onClick={remove}>
              Confirm removal
            </button>
          </div>
        </Dialog>
      )}
    </>
  );
}

export function OpenAiSettings() {
  const { api, session } = useSession();
  // Signing in with ChatGPT uses the owner's plan on this computer. A member brings their own API key.
  const member = session.role === "member";
  const status = useQuery({
    queryKey: ["openai"],
    queryFn: ({ signal }) => api.openAi(signal),
    refetchInterval: (query) => (query.state.data?.chatGpt.signIn === "pending" ? 2000 : false),
  });
  const [shown, setShown] = useState<OpenAiProvider>();
  const current = status.data;
  const selected = current ? asProvider(current.provider) : member ? "platform" : "chatgpt";
  const view = member ? "platform" : (shown ?? selected);
  const inUse = current ? saved(current, selected) : null;
  return (
    <State pending={status.isPending} error={status.isError} retry={status.refetch}>
      {current && (
        <>
          <section className="panel stack" aria-label="OpenAI connection">
            <div className="between">
              <div>
                <h2>OpenAI</h2>
                <p>
                  DayByDay asks OpenAI whether an incoming email needs a task, an event or nothing.
                </p>
              </div>
              <span className={current.ready ? "badge green" : "badge amber"}>
                {current.ready ? "Ready" : "Not ready"}
              </span>
            </div>
            <p>
              Both connections send the same request: the sender, recipients, subject and up to
              12,000 characters of the message text.
            </p>
            {member && (
              <ContextHint>
                Your OpenAI API key is kept private to your account. Only you and this computer can
                use it, and OpenAI bills it to you.
              </ContextHint>
            )}
            {!member && (
              <fieldset className="segmented">
                <legend>Connection</legend>
                <div>
                  {openAiProviders.map((id) => (
                    <label key={id}>
                      <input
                        type="radio"
                        name="openai-provider"
                        value={id}
                        checked={view === id}
                        onChange={() => setShown(id)}
                      />
                      <span>
                        {providerLabel(id)}
                        {selected === id && <small>In use</small>}
                      </span>
                    </label>
                  ))}
                </div>
              </fieldset>
            )}
            {current.ready && inUse ? (
              <p role="status">
                In use: {providerLabel(selected)} · {describe(inUse.model, inUse.effort)}
              </p>
            ) : (
              <p role="alert">
                {providerLabel(selected)} is selected but not ready.{" "}
                {message(new ApiFailure(0, current.problem ?? "openai_model_required"))}
              </p>
            )}
            {view !== selected && (
              <ContextHint>
                DayByDay uses the {providerLabel(selected)} now. Save a model below to switch to the{" "}
                {providerLabel(view)}.
              </ContextHint>
            )}
          </section>
          {view === "chatgpt" ? (
            <ChatGptPanel status={current} />
          ) : (
            <PlatformPanel status={current} />
          )}
        </>
      )}
    </State>
  );
}
