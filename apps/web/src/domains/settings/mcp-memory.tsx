import { useId, useState, type FormEvent } from "react";
import { useQuery } from "@tanstack/react-query";
import { Save } from "lucide-react";
import { useSession, useWrite } from "../../providers/session";
import type { McpSettings, Schema } from "../../shared/types/contracts";
import { ContextHint, State } from "../../shared/ui/controls";
import { Field } from "../../shared/ui/form-fields";

type Connection = Schema["OAuthConnectionDto"];

// The questions and answers are the memory, so an assistant needs both permissions to use them.
const memoryPermissions = ["memory:read", "memory:write"];
const reachesMemory = (scopes: string[]) =>
  memoryPermissions.every((scope) => scopes.includes(scope));

const choices = [
  {
    value: true,
    short: "Yes",
    title: "Yes, it is my central memory",
    detail:
      "The assistant is told to look in Memory, your questions and answers, before it replies, and to save there what you tell it.",
  },
  {
    value: false,
    short: "No",
    title: "No, only when I ask",
    detail: "The assistant is told to read and save here only when you ask it to.",
  },
] as const;

// The question of the approval page. Nothing is selected for the user, and the server refuses an approval without it.
export function MemoryQuestion({
  assistant,
  scopes,
  value,
  onChange,
  disabled,
}: {
  assistant: string;
  scopes: string[];
  value: boolean | null;
  onChange: (value: boolean) => void;
  disabled: boolean;
}) {
  return (
    <fieldset disabled={disabled} className="min-w-0">
      <legend>
        <strong>Is DayByDay your central memory for {assistant}?</strong>
      </legend>
      <div className="permissions">
        {choices.map((choice) => (
          <label key={choice.short} className="check">
            <input
              type="radio"
              name="central-memory"
              checked={value === choice.value}
              onChange={() => onChange(choice.value)}
            />
            <span>
              {choice.title}
              <small>{choice.detail}</small>
            </span>
          </label>
        ))}
      </div>
      {value && !reachesMemory(scopes) && (
        <div className="mt-4">
          <p role="status">
            Your questions and answers are the memory. Select the permissions to read and to edit
            them too, or {assistant} cannot use it.
          </p>
        </div>
      )}
    </fieldset>
  );
}

function asked({ centralMemory, centralMemoryAskedUtc }: Connection) {
  const date = centralMemoryAskedUtc && new Date(centralMemoryAskedUtc).toLocaleString();
  if (centralMemory == null) return date ? "No answer yet · Last asked " + date : "No answer yet";
  if (!date) return "";
  // A Yes is never asked about again, so its date is the one of the answer.
  return (centralMemory ? "Answered " : "Last asked or answered ") + date;
}

// The answer for one connected assistant. A choice is saved at once, like the other switches of this page.
export function MemoryAnswer({
  item,
  value: chosen,
  save,
}: {
  item: Connection;
  value: boolean | null;
  save: (confirmed: boolean) => void;
}) {
  const note = useId();
  return (
    <div>
      <fieldset className="segmented" aria-describedby={note}>
        <legend>Central memory</legend>
        <div>
          {choices.map(({ value, short }) => (
            <label key={short}>
              <input
                type="radio"
                name={"central-memory-" + item.id}
                checked={chosen === value}
                onChange={() => save(value)}
              />
              <span>{short}</span>
            </label>
          ))}
        </div>
      </fieldset>
      <div className="mt-2">
        <p id={note} className="hint">
          {asked(item)}
        </p>
        {chosen && !reachesMemory(item.scopes) && (
          <p>
            It may not read and edit your questions and answers, so it cannot use them as its
            memory. Connect it again to add those permissions.
          </p>
        )}
      </div>
    </div>
  );
}

const events = new Map([
  ["memory_asked", "DayByDay asked about your central memory"],
  ["memory_confirmed", "Central memory set to Yes"],
  ["memory_declined", "Central memory set to No"],
]);
// Where a question or an answer went through. A program can fill in a form, so the list never says that a person did.
const channels = new Map([
  ["approval", "on the approval page"],
  ["settings", "in Settings"],
  ["form", "through a form in the assistant"],
  ["chat", "through the conversation"],
]);

export function memoryEvent({ event, detail }: Schema["OAuthAuditDto"]) {
  const text = events.get(event);
  const channel = channels.get(detail);
  return text && channel ? `${text} ${channel}` : text;
}

const maxRules = 600;
const intervals = [
  [7, "7 days"],
  [30, "30 days"],
  [90, "90 days"],
  [0, "Never"],
] as const;

function RulesForm({ settings, stale }: { settings: McpSettings; stale: boolean }) {
  const { api, write, busy, error } = useWrite();
  const [rules, setRules] = useState(settings.rules);
  const [askDays, setAskDays] = useState(Number(settings.askDays));
  const counter = useId();
  function save(event: FormEvent) {
    event.preventDefault();
    if (!stale) void write(() => api.saveMcpSettings({ rules, askDays }));
  }
  return (
    <form className="stack field-form" onSubmit={save} autoComplete="off">
      <div className="form-field">
        <Field
          label="Rules"
          description="Plain text for every assistant. Keep passwords, keys and codes out."
        >
          <textarea
            rows={5}
            value={rules}
            maxLength={maxRules}
            aria-describedby={counter}
            placeholder="Answer in French. Ask me before you add anything on a weekend."
            onChange={(event) => setRules(event.target.value)}
          />
        </Field>
        <p id={counter} className="hint">
          {rules.length} of {maxRules} characters
        </p>
      </div>
      <Field
        label="Ask again after a No"
        description="How long DayByDay waits before it asks again whether it is your central memory. A Yes is never asked about again, and you can change it under Connected assistants. An assistant without an answer is asked about once a day."
      >
        <select value={askDays} onChange={(event) => setAskDays(Number(event.target.value))}>
          {intervals.map(([days, label]) => (
            <option key={days} value={days}>
              {label}
            </option>
          ))}
        </select>
      </Field>
      {error && <p role="alert">{error}</p>}
      <div className="actions">
        <button className="primary" type="submit" disabled={busy || stale}>
          <Save />
          Save rules
        </button>
      </div>
    </form>
  );
}

// What the user tells every assistant they connect. Only this page changes it, never an assistant.
export function AssistantRules() {
  const { api } = useSession();
  const settings = useQuery({ queryKey: ["mcp-settings"], queryFn: api.mcpSettings });
  const current = settings.data;
  return (
    <section className="panel stack" aria-label="Rules for your assistants">
      <div>
        <h2>Rules for your assistants</h2>
        <p>
          DayByDay gives this text to every assistant you connect. Write how they should work for
          you.
        </p>
      </div>
      <State pending={settings.isPending} error={settings.isError} retry={settings.refetch} />
      {current && (
        <RulesForm
          key={JSON.stringify([current.rules, current.askDays])}
          settings={current}
          stale={settings.isError}
        />
      )}
      <ContextHint>
        Your rules add no permission. Each assistant decides how it follows them, and only you can
        change them here.
      </ContextHint>
    </section>
  );
}
