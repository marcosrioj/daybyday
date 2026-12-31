import { useState, type FormEvent, type ReactNode } from "react";
import { RotateCcw, Save } from "lucide-react";
import { codeText } from "../../platform/api";
import { effortLabel } from "../../platform/openai";
import { useLocale } from "../../providers/preferences";
import { useWrite } from "../../providers/session";
import { zones } from "../../shared/constants/app";
import type {
  MessageAi,
  MessageAiRequest,
  MessageAiScope,
  Schema,
} from "../../shared/types/contracts";
import { State } from "../../shared/ui/controls";
import { Field, FormSection } from "../../shared/ui/form-fields";
import { RouteLink } from "../../shared/ui/route-link";
import { SearchSelect } from "../../shared/ui/search-select";
import { reasonText } from "../messages/message-text";
import { ProblemCard } from "../messages/problem-card";
import { useTasks } from "../planning/tasks";
import { smsSettingsPath } from "../sms/use-sms";

// The words of the permission are what the user agrees to. Other words need another version here and in
// MessageNotices.Reading on the server, which refuses an answer to an earlier text.
const noticeVersion = "2026-12-30";

const timeZones = zones.map((value) => ({ value, label: value }));

export const operations = {
  replies: [
    "Understand replies",
    "OpenAI reads an answer that is not a clear command such as DONE, YES or STOP. By itself this changes and sends nothing.",
  ],
  matching: [
    "Find the conversation",
    "When an answer could belong to several conversations or reminders, OpenAI picks the right one or none.",
  ],
  confirmations: [
    "Recognize confirmations",
    "A clear yes of a person to the present time marks the appointment as confirmed by them. It changes no time.",
  ],
  actions: [
    "Act on my reminders",
    "You answer a reminder in your own words, and the task is completed or the reminder comes again later.",
  ],
  relay: [
    "Pass on my words",
    "You answer a reminder with words for somebody, and they go to that person exactly as you wrote them, without asking you again.",
  ],
  sorting: [
    "Sort messages",
    "OpenAI looks for tasks and events in what arrives, also from people you do not know. By itself this adds and changes nothing.",
  ],
  creation: [
    "Add tasks and events",
    "Review first shows you each one before it is added. Automatic adds it at once, and you can take it back.",
  ],
  linking: [
    "Link to what I have",
    "A message about a task or an event that you have is linked to it. The task or event stays as it is.",
  ],
  suggestions: [
    "Suggest changes",
    "You see a new time, place or note beside the present one. Nothing changes until you say so.",
  ],
} as const;

type Operation = keyof typeof operations;
const replySteps = ["matching", "confirmations", "actions", "relay"] as const;
const plannerSteps = ["creation", "linking", "suggestions"] as const;
const all = Object.keys(operations) as Operation[];

const states = new Map([
  ["enabled", ["On", "badge green"]],
  ["disabled", ["Off", "badge"]],
  ["paused", ["Paused", "badge amber"]],
  ["permission", ["Needs your permission", "badge amber"]],
  ["unavailable", ["Not available", "badge red"]],
  ["blocked", ["Held back", "badge amber"]],
]);

const choices = new Map([
  ["on", "On"],
  ["off", "Off"],
  ["review", "Review first"],
  ["automatic", "Automatic"],
]);
const choiceText = (value: string) => choices.get(value) ?? value;

const channelDefaults = (channel: string) =>
  channel === "sms" ? "SMS defaults" : "email defaults";

// Where a choice comes from, for somebody who looks at one account and wonders.
const originText = (origin: string, channel: string) =>
  origin === "account"
    ? "chosen for this account"
    : origin === "channel"
      ? "from your " + channelDefaults(channel)
      : origin === "personal"
        ? "from your personal defaults"
        : "not chosen yet";

const sentence = (text: string) => text[0].toUpperCase() + text.slice(1);

const flag = (value?: string | null) => (value ? value === "on" : null);
const word = (value: boolean | string | null | undefined) =>
  value == null ? "" : typeof value === "string" ? value : value ? "on" : "off";

function savedValues(scope: MessageAiScope): MessageAiRequest {
  const saved = (name: Operation) =>
    scope.operations.find(({ operation }) => operation === name)?.choice ?? null;
  return {
    channel: scope.channel,
    accountId: scope.accountId,
    version: scope.version,
    paused: scope.paused,
    allowed: !!scope.allowedUtc,
    noticeVersion: null,
    replies: flag(saved("replies")),
    matching: flag(saved("matching")),
    confirmations: flag(saved("confirmations")),
    actions: flag(saved("actions")),
    relay: flag(saved("relay")),
    sorting: flag(saved("sorting")),
    creation: saved("creation"),
    linking: flag(saved("linking")),
    suggestions: flag(saved("suggestions")),
    notices: flag(scope.notices.choice),
    zone: scope.zone?.choice ?? null,
    taskListId: scope.taskList.choice,
  };
}

const inherited = {
  replies: null,
  matching: null,
  confirmations: null,
  actions: null,
  relay: null,
  sorting: null,
  creation: null,
  linking: null,
  suggestions: null,
  notices: null,
  zone: null,
  taskListId: null,
};

function ChoiceField({
  label,
  description,
  value,
  parent,
  options,
  disabled,
  change,
  children,
}: {
  label: string;
  description: string;
  value: string;
  // Where the value comes from without a choice here, and which one it is then.
  parent: string;
  options: string[];
  disabled: boolean;
  change: (value: string) => void;
  children?: ReactNode;
}) {
  return (
    <div className="message-operation">
      <Field label={label} description={description}>
        <select value={value} disabled={disabled} onChange={(event) => change(event.target.value)}>
          <option value="">{parent}</option>
          {options.map((option) => (
            <option key={option} value={option}>
              {choiceText(option)}
            </option>
          ))}
        </select>
      </Field>
      {children}
    </div>
  );
}

// What a saved choice comes to now, where it was made, and what holds it back.
function OperationState({
  operation: { state, reason, value, origin },
  channel,
  limited,
}: {
  operation: Schema["MessageAiOperationDto"];
  channel: string;
  // Nothing more is read today.
  limited: boolean;
}) {
  const [text, badge] = limited
    ? ["Limit reached", "badge amber"]
    : (states.get(state) ?? ["Unknown", "badge"]);
  const why = limited ? "reading_limit" : reason;
  const chosen = choiceText(value);
  return (
    <p className="message-state">
      <span className={badge}>{text}</span>{" "}
      <small>
        {sentence((chosen === text ? "" : chosen + ", ") + originText(origin, channel))}.{" "}
        {why && (codeText(why) ?? reasonText(why, channel || "email", true))}
      </small>
    </p>
  );
}

// The agreement for one account. A wider choice never gives it, and it can be taken back here at any time.
function Permission({
  scope,
  allowed,
  agreed,
  wider,
  current,
  disabled,
  allow,
  agree,
}: {
  scope: MessageAiScope;
  allowed: boolean;
  agreed: boolean;
  // The choices ask for more than an earlier agreement covers.
  wider: boolean;
  // The words here are the ones that the server asks for.
  current: boolean;
  disabled: boolean;
  allow: (allowed: boolean) => void;
  agree: (agreed: boolean) => void;
}) {
  const { stamp } = useLocale();
  return (
    <FormSection title="Permission for this account">
      <div className="message-notice">
        <p>
          <strong>What OpenAI gets.</strong> For the choices below:{" "}
          {scope.channel === "sms"
            ? "what you and other people text to the service number, with the name of the writer, "
            : "the text and subject of a message, the names and visible addresses in it, the beginning of what it quotes or forwards, "}
          the last messages of the conversation, and the titles, times and places of your tasks and
          events that it could be about.
        </p>
        <p>
          <strong>What it never gets.</strong>{" "}
          {scope.channel === "sms" ? "A STOP and pictures. " : "Files and hidden recipients. "}
          DayByDay adds no phone number, takes out codes and passwords that it recognizes, and asks
          OpenAI not to keep any of it.
        </p>
        <p>
          <strong>What can happen without asking you.</strong> Only what you turn on below. A change
          that somebody asks for in a message always waits for you.
        </p>
      </div>
      {scope.allowedUtc && (
        <p>
          You allowed it on {stamp(scope.allowedUtc)}
          {scope.former && ", before messages came together here, for the uses that you had then."}
        </p>
      )}
      {!current && <p role="alert">Refresh the page to read the words that you agree to.</p>}
      <label className="check">
        <input
          type="checkbox"
          checked={allowed}
          disabled={disabled || (!allowed && !current)}
          onChange={(event) => allow(event.target.checked)}
        />
        <span>
          OpenAI may read the messages of {scope.account}
          <small>Without this, no choice below does anything for this account.</small>
        </span>
      </label>
      {wider && (
        <label className="check">
          <input
            type="checkbox"
            checked={agreed}
            disabled={disabled || !current}
            onChange={(event) => agree(event.target.checked)}
          />
          <span>
            I agree to the new uses as well
            <small>Your earlier permission does not cover them.</small>
          </span>
        </label>
      )}
    </FormSection>
  );
}

export function MessageAiForm({
  scope,
  settings,
  name,
}: {
  scope: MessageAiScope;
  settings: MessageAi;
  name: string;
}) {
  const { api, write, error, busy } = useWrite();
  const saved = savedValues(scope);
  const [draft, setDraft] = useState(saved);
  const [agreed, setAgreed] = useState(false);
  const tasks = useTasks();
  const lists = tasks.data?.lists ?? [];
  const update = (patch: Partial<MessageAiRequest>) => setDraft({ ...draft, ...patch });
  const changed = JSON.stringify(saved) !== JSON.stringify(draft);
  // The scope that counts where this one says nothing.
  const parent = scope.channel
    ? settings.scopes.find(
        (row) => !row.accountId && row.channel === (scope.accountId ? scope.channel : ""),
      )
    : undefined;
  const wide = !scope.channel
    ? "defaults"
    : scope.accountId
      ? channelDefaults(scope.channel)
      : "personal defaults";
  // A user who looks at one scope sees no other, so the wider one goes by its name.
  const like = parent ? "As in my " + wide : "Default";
  const above = (name: Operation) =>
    parent?.operations.find(({ operation }) => operation === name)?.value ?? "off";
  const valueOf = (name: Operation) => word(draft[name]) || above(name);
  const current = settings.noticeVersion === noticeVersion;
  // An earlier permission covers what the account had then. Everything else that is turned on needs a new one.
  const wider =
    scope.former &&
    draft.allowed &&
    all.some((name) => draft[name] !== saved[name] && valueOf(name) !== "off");
  const asks = draft.allowed && (!scope.allowedUtc || wider);
  const valid = changed && !busy && (!asks || (current && (agreed || !scope.former)));
  const spent = (channel: string, operation: string) =>
    settings.limits.some(
      (row) =>
        row.operation === operation &&
        (!row.channel || row.channel === channel) &&
        Number(row.used) >= Number(row.limit),
    );

  function save(event: FormEvent) {
    event.preventDefault();
    if (!valid) return;
    void write(() => api.saveMessageAi({ ...draft, noticeVersion: asks ? noticeVersion : null }));
  }

  function option(name: Operation) {
    const [label, description] = operations[name];
    const operation = scope.operations.find((row) => row.operation === name);
    const limit = name === "replies" || replySteps.some((step) => step === name);
    return (
      <ChoiceField
        key={name}
        label={label}
        description={description}
        value={word(draft[name])}
        parent={`${like}: ${choiceText(above(name))}`}
        options={name === "creation" ? ["off", "review", "automatic"] : ["off", "on"]}
        disabled={busy}
        change={(value) => update({ [name]: name === "creation" ? value || null : flag(value) })}
      >
        {operation && (
          <OperationState
            operation={operation}
            channel={scope.channel}
            limited={
              operation.state === "enabled" && spent(scope.channel, limit ? "replies" : "sorting")
            }
          />
        )}
      </ChoiceField>
    );
  }

  return (
    <form
      className="panel stack field-form"
      aria-label="AI choices"
      onSubmit={save}
      autoComplete="off"
      data-unsaved={changed || undefined}
    >
      <div>
        <h2>{name}</h2>
        {scope.model && (
          <p>
            Model {scope.model} · reasoning {effortLabel(scope.effort ?? "").toLowerCase()}
          </p>
        )}
      </div>
      {scope.problem && <ProblemCard code={scope.problem} />}
      <label className="check">
        <input
          type="checkbox"
          checked={draft.paused}
          disabled={busy}
          onChange={(event) => update({ paused: event.target.checked })}
        />
        <span>
          Pause OpenAI here
          <small>
            {scope.accountId
              ? "Your choices stay as they are. Messages still arrive, and OpenAI reads none of them."
              : "It pauses every account below, whatever it chose. Your choices stay as they are."}
          </small>
        </span>
      </label>
      {scope.accountId && (
        <Permission
          scope={scope}
          allowed={draft.allowed}
          agreed={agreed}
          wider={wider}
          current={current}
          disabled={busy}
          allow={(allowed) => {
            update({ allowed });
            setAgreed(false);
          }}
          agree={setAgreed}
        />
      )}
      <FormSection title="Replies">
        {option("replies")}
        <details className="message-more" open={valueOf("replies") !== "off"}>
          <summary>What may follow from a reply</summary>
          <div className="grid">{replySteps.map(option)}</div>
        </details>
      </FormSection>
      <FormSection title="Tasks and events">
        {option("sorting")}
        <details className="message-more" open={valueOf("sorting") !== "off"}>
          <summary>What may follow from sorting</summary>
          <div className="grid">{plannerSteps.map(option)}</div>
        </details>
      </FormSection>
      <FormSection title="For new tasks and events">
        <div className="grid">
          <div>
            <SearchSelect
              label="Task list"
              description="New tasks from messages go here."
              value={draft.taskListId ?? ""}
              options={lists.map((item) => ({ value: item.id, label: item.title }))}
              placeholder={like}
              clearLabel={like}
              disabled={busy || tasks.isPending}
              onChange={(value) => update({ taskListId: value || null })}
            />
            <small>
              Now{" "}
              {scope.taskList.value
                ? (lists.find(({ id }) => id === scope.taskList.value)?.title ??
                  "a list that no longer exists")
                : "your default list"}
              , {originText(scope.taskList.origin, scope.channel)}.
            </small>
            {tasks.isError && <State pending={false} error retry={tasks.refetch} />}
          </div>
          {scope.zone && (
            <div>
              <SearchSelect
                label="Time zone"
                description="Words such as “tomorrow at three” in an email are read in this time zone. Texts use the one of your phone."
                options={timeZones}
                value={draft.zone ?? ""}
                onChange={(value) => update({ zone: value || null })}
                clearLabel={like}
                placeholder={like}
                disabled={busy}
              />
              <small>
                Now {scope.zone.value}, {originText(scope.zone.origin, scope.channel)}.
              </small>
            </div>
          )}
          <ChoiceField
            label="Tell me in the bell"
            description="The bell shows new tasks and events, and suggestions in conversations linked to a task or event."
            value={word(draft.notices)}
            parent={`${like}: ${choiceText(parent?.notices.value ?? "on")}`}
            options={["on", "off"]}
            disabled={busy}
            change={(value) => update({ notices: flag(value) })}
          >
            <small>
              Now {choiceText(scope.notices.value ?? "on").toLowerCase()},{" "}
              {originText(scope.notices.origin, scope.channel)}.
            </small>
          </ChoiceField>
        </div>
        {!scope.zone && (
          <p>
            Texts use the time zone of your phone.{" "}
            <RouteLink page="settings" path={smsSettingsPath} className="record-link">
              Open SMS settings
            </RouteLink>
          </p>
        )}
      </FormSection>
      {error && <p role="alert">{error}</p>}
      <div className="actions">
        <button type="submit" className="primary" disabled={!valid}>
          <Save aria-hidden />
          Save AI choices
        </button>
        <button type="button" disabled={busy} onClick={() => update(inherited)}>
          <RotateCcw aria-hidden />
          {parent ? "Use my " + wide : "Use the defaults"}
        </button>
        {changed && (
          <button
            type="button"
            disabled={busy}
            onClick={() => {
              setDraft(saved);
              setAgreed(false);
            }}
          >
            Discard changes
          </button>
        )}
      </div>
      {asks && !valid && changed && (
        <p role="status">Agree to the new uses, or take them back, to save.</p>
      )}
    </form>
  );
}
