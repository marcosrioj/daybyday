import { useEffect, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Bot, Save, Unplug } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useSession, useWrite } from "../../providers/session";
import { chatGptCallback, chatGptSignInUrl, effortLabel } from "../../platform/chatgpt";
import { useRoute } from "../../shared/lib/route";
import type { ChatGptModel, ChatGptStatus } from "../../shared/types/contracts";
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
  ["storage", "ChatGPT settings are unavailable. Check the ChatGPT folder on the host computer."],
]);

function ModelChoice({ status }: { status: ChatGptStatus }) {
  const { api } = useSession();
  const { write, busy, error } = useWrite();
  const models = useQuery({
    queryKey: ["chatgpt-models"],
    queryFn: ({ signal }) => api.chatGptModels(signal),
    staleTime: 300_000,
  });
  const [model, setModel] = useState(status.model ?? "");
  const [effort, setEffort] = useState(status.effort ?? "");
  const choice: ChatGptModel | undefined = models.data?.find((item) => item.id === model);
  useEffect(() => {
    // Keep the level valid for the selected model. Default to its lowest level, which uses the least.
    if (choice && !choice.efforts.includes(effort)) setEffort(choice.efforts[0] ?? "");
  }, [choice, effort]);
  const changed = model !== (status.model ?? "") || effort !== (status.effort ?? "");
  return (
    <State pending={models.isPending} error={models.isError} retry={models.refetch}>
      {models.data && (
        <form
          className="stack"
          onSubmit={(event) => {
            event.preventDefault();
            if (!choice) return;
            void write(() => api.saveChatGpt({ model, effort: effort || null }));
          }}
        >
          <div className="grid">
            <Field
              label="Model"
              description="Models available to this ChatGPT account, in the order ChatGPT lists them."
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
              description="Lower levels respond faster and use less of your plan. Higher levels may sort unclear email better."
            >
              <select
                value={effort}
                disabled={busy || !choice?.efforts.length}
                onChange={(e) => setEffort(e.target.value)}
              >
                {!choice?.efforts.length && <option value="">Model default</option>}
                {choice?.efforts.map((level) => (
                  <option key={level} value={level}>
                    {effortLabel(level)}
                  </option>
                ))}
              </select>
            </Field>
          </div>
          <ContextHint>
            For the lowest cost, choose the smallest model and the lowest reasoning level. Each
            incoming email that passes the inbox filters uses one request.
          </ContextHint>
          {error && <p role="alert">{error}</p>}
          <div className="actions">
            <button className="primary" type="submit" disabled={busy || !choice || !changed}>
              <Save />
              Save model
            </button>
          </div>
        </form>
      )}
    </State>
  );
}

export function ChatGptSettings() {
  const { api } = useSession();
  const { intl } = useLocale();
  const queries = useQueryClient();
  const { write, busy, error } = useWrite();
  const { path, navigate } = useRoute();
  const status = useQuery({
    queryKey: ["chatgpt"],
    queryFn: ({ signal }) => api.chatGpt(signal),
    refetchInterval: (query) => (query.state.data?.signIn === "pending" ? 2000 : false),
  });
  const current = status.data;
  const confirming =
    !import.meta.env.DEV && !!current?.connected && path.length === 2 && path[1] === "disconnect";
  const close = () => navigate(["chatgpt"], true);
  function connect() {
    if (import.meta.env.DEV) return;
    void write(
      async () => chatGptSignInUrl(await api.connectChatGpt()),
      (url) => {
        void queries.invalidateQueries({ queryKey: ["chatgpt"] });
        location.assign(url);
      },
      false,
    );
  }
  function disconnect() {
    if (!confirming || busy || !stillReviewing("chatgpt", "disconnect")) return;
    close();
    void write(() => api.disconnectChatGpt());
  }
  return (
    <State pending={status.isPending} error={status.isError} retry={status.refetch}>
      {current && (
        <>
          <section className="panel stack">
            <div className="between">
              <div>
                <h2>ChatGPT</h2>
                <p>
                  {current.email || "Sign in with your ChatGPT account to sort incoming email."}
                </p>
              </div>
              <span className={current.connected && current.planEnabled ? "badge green" : "badge"}>
                {current.connected
                  ? current.planEnabled
                    ? "Connected"
                    : "No plan access"
                  : "Disconnected"}
              </span>
            </div>
            <p>
              DayByDay uses your ChatGPT plan to decide whether an incoming email needs a task, an
              event or nothing. Each request includes the sender, recipients, subject and up to
              12,000 characters of the message text.
            </p>
            {current.signIn === "pending" && <p role="status">Waiting for ChatGPT sign-in…</p>}
            {current.signInError && (
              <p role="alert">
                {failures.get(current.signInError) ?? "ChatGPT could not connect. Try again."}
              </p>
            )}
            {current.connected && current.renewByUtc && (
              <ContextHint>
                Access renews while DayByDay uses it. Sign in again if it stays unused until{" "}
                {intl.formatDate(current.renewByUtc, { dateStyle: "medium" })}.
              </ContextHint>
            )}
            {import.meta.env.DEV ? (
              <ContextHint>
                The demo uses sample data. Connect ChatGPT on the installed app.
              </ContextHint>
            ) : (
              <>
                <div className="actions">
                  <button className="primary" disabled={busy} onClick={connect}>
                    <Bot />
                    {current.connected ? "Sign in again" : "Sign in with ChatGPT"}
                  </button>
                  {current.connected && (
                    <button
                      className="danger"
                      disabled={busy}
                      onClick={() => navigate(["chatgpt", "disconnect"])}
                    >
                      <Unplug />
                      Disconnect ChatGPT
                    </button>
                  )}
                </div>
                <ContextHint>
                  Sign in from a browser on the host computer. ChatGPT returns to {chatGptCallback},
                  then to this page.
                </ContextHint>
              </>
            )}
            {error && <p role="alert">{error}</p>}
          </section>
          {current.connected && current.planEnabled && (
            <section className="panel stack" aria-label="ChatGPT model">
              <h2>Model</h2>
              {current.model ? (
                <p>
                  Current: {current.model}
                  {current.effort ? " · " + effortLabel(current.effort) : ""}
                </p>
              ) : (
                <p role="status">Choose a model before DayByDay can sort incoming email.</p>
              )}
              <ModelChoice key={(current.model ?? "") + (current.effort ?? "")} status={current} />
            </section>
          )}
          {confirming && (
            <Dialog title="Disconnect ChatGPT" close={close}>
              <p>
                DayByDay will stop sorting incoming email and revoke its ChatGPT access. Existing
                tasks and events remain.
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
      )}
    </State>
  );
}
