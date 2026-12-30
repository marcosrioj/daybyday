import { useState, type ChangeEvent } from "react";
import { useQuery } from "@tanstack/react-query";
import {
  Bot,
  CalendarSync,
  Gauge,
  KeyRound,
  Mail,
  MessageSquareText,
  Paperclip,
  RotateCcw,
  Save,
  Settings2,
  UserPlus,
} from "lucide-react";
import { useSession, useWrite } from "../../providers/session";
import { effortLabel, smsEffortLabel } from "../../platform/openai";
import type { Schema } from "../../shared/types/contracts";
import { EmptyState, SearchField, State } from "../../shared/ui/controls";
import { ListFilterField, ListFilters } from "../../shared/ui/list-controls";
import { SectionTitle } from "../../shared/ui/section-title";

type Variable = Schema["VariableDto"];

const sources = new Map([
  ["database", "Saved here"],
  ["environment", "From the host environment"],
  ["default", "Built-in default"],
]);
const icons = new Map([
  ["Sign-up", UserPlus],
  ["User limits", Gauge],
  ["Email attachments", Paperclip],
  ["Assistant access", KeyRound],
  ["Task and calendar sync", CalendarSync],
  ["Gmail notifications", Mail],
  ["OpenAI", Bot],
  ["Text messages", MessageSquareText],
]);

const labels = new Map([
  ["ENV_SIGNUP", "Sign-up"],
  ["ENV_SIGNUPS_PER_HOUR", "Sign-ups per hour"],
  ["ENV_USER_TASKS", "Tasks per person"],
  ["ENV_USER_QUESTIONS", "Questions per person"],
  ["ENV_USER_EVENTS", "Events per person"],
  ["ENV_USER_BACKUPS", "Backups per person"],
  ["ENV_MAIL_FILES", "Files per email"],
  ["ENV_MAIL_FILES_MIB", "File size per email (MiB)"],
  ["ENV_SYNC_POLL_MINUTES", "Sync interval (minutes)"],
  ["ENV_SYNC_PARALLEL", "Simultaneous syncs"],
  ["ENV_OPENAI_REPLIES_DAILY", "Replies read per person"],
  ["ENV_OPENAI_SORTING_DAILY", "Messages sorted per person"],
  ["ENV_OPENAI_SMS_SORTING_DAILY", "Texts within the sorting limit"],
  ["ENV_OPENAI_SENDER_DAILY", "Messages sorted per sender"],
  ["ENV_SMS_STOP", "Stop all texts"],
  ["ENV_SMS_LIVE_REMINDERS", "Personal reminders"],
  ["ENV_SMS_LIVE_ACTIONS", "Actions by reply"],
  ["ENV_SMS_LIVE_PARTICIPANTS", "Messages to participants"],
  ["ENV_SMS_LIVE_REPLIES", "Forward replies"],
  ["ENV_SMS_LIVE_RESPONSIBILITY", "Text without recorded consent"],
  ["ENV_SMS_BUDGET", "Monthly budget (cents)"],
  ["ENV_SMS_PRICE_OUT", "Sent segment"],
  ["ENV_SMS_PRICE_IN", "Received segment"],
  ["ENV_SMS_PRICE_CARRIER", "Carrier fee"],
  ["ENV_SMS_PRICE_NUMBER", "Monthly number rental"],
  ["ENV_SMS_PRICE_VERIFY", "Phone verification"],
  ["ENV_SMS_USER_DAILY", "Daily texts per person"],
  ["ENV_SMS_RECIPIENT_DAILY", "Daily texts per recipient"],
  ["ENV_SMS_VERIFY_DAILY", "Daily verifications"],
  ["ENV_SMS_VALID_MINUTES", "Delivery window (minutes)"],
  ["ENV_SMS_KEEP_DAYS", "Conversation retention (days)"],
  ["ENV_SMS_QUARANTINE_DAYS", "Number quarantine (days)"],
]);

function labelFor(name: string) {
  const words = name.replace(/^ENV_/, "").toLowerCase().replaceAll("_", " ");
  return (
    labels.get(name) ??
    (words[0].toUpperCase() + words.slice(1))
      .replace("Openai", "OpenAI")
      .replace(/\bsms\b/i, "SMS")
      .replace("Oauth", "OAuth")
  );
}

function choiceLabel(name: string, choice: string) {
  if (name === "ENV_OPENAI_REASONING") return effortLabel(choice);
  if (name === "ENV_OPENAI_SMS_REASONING") return smsEffortLabel(choice);
  return choice;
}

function VariableRow({ item, hidden }: { item: Variable; hidden: boolean }) {
  const { api, write, busy, error } = useWrite();
  const [draft, setDraft] = useState<{ value: string; original: string }>();
  const value = draft?.value ?? item.value;
  const changed = value !== item.value;
  const conflict = changed && draft?.original !== item.value;
  const id = "variable-" + item.name;
  const label = labelFor(item.name);
  const field = {
    id,
    value,
    disabled: busy,
    "aria-describedby": id + "-help",
    onChange: (event: ChangeEvent<HTMLInputElement | HTMLSelectElement>) => {
      const next = event.target.value;
      setDraft(
        next === item.value ? undefined : { value: next, original: draft?.original ?? item.value },
      );
    },
  };
  return (
    <li hidden={hidden} data-unsaved={changed || undefined}>
      <form
        className="variable-editor"
        autoComplete="off"
        onSubmit={(event) => {
          event.preventDefault();
          if (!busy && changed && !conflict)
            void write(
              () => api.saveVariable(item.name, value),
              () => setDraft(undefined),
            );
        }}
      >
        <div className="variable-name">
          <label htmlFor={id}>{label}</label>
          <span className={item.source === "database" ? "badge green" : "badge"}>
            {sources.get(item.source) ?? item.source}
          </span>
          <code>{item.name}</code>
          <small id={id + "-help"}>{item.summary}</small>
        </div>
        <div className="variable-actions">
          {item.kind === "flag" ? (
            <select {...field}>
              <option value="1">On</option>
              <option value="0">Off</option>
            </select>
          ) : item.kind === "choice" ? (
            <select {...field}>
              {item.choices.map((choice) => (
                <option key={choice} value={choice}>
                  {choiceLabel(item.name, choice)}
                </option>
              ))}
            </select>
          ) : item.kind === "count" ? (
            <input
              {...field}
              type="number"
              inputMode="numeric"
              required
              min={item.min}
              max={item.max}
            />
          ) : (
            <input
              {...field}
              type={item.kind === "address" ? "url" : "text"}
              spellCheck={false}
              maxLength={item.kind === "address" ? 300 : 320}
              placeholder={item.name === "ENV_OPENAI_SMS_MODEL" ? smsEffortLabel("") : "None"}
            />
          )}
          <button
            className={changed ? "primary" : ""}
            type="submit"
            disabled={busy || !changed || conflict}
            aria-label={"Save " + label}
          >
            <Save aria-hidden /> Save
          </button>
          <button
            type="button"
            className="quiet"
            disabled={busy || item.source !== "database" || conflict}
            aria-label={"Reset " + label}
            onClick={() =>
              void write(
                () => api.resetVariable(item.name),
                () => setDraft(undefined),
              )
            }
          >
            <RotateCcw aria-hidden /> Reset
          </button>
        </div>
      </form>
      {conflict && (
        <div className="notice">
          <p role="alert">
            This setting changed elsewhere. Its current value is{" "}
            <strong>{item.value || "empty"}</strong>.
          </p>
          <div className="actions">
            <button onClick={() => setDraft(undefined)}>Use current value</button>
            <button onClick={() => setDraft({ value, original: item.value })}>Keep my edit</button>
          </div>
        </div>
      )}
      {error && <p role="alert">{error}</p>}
    </li>
  );
}

// The two largest groups have the same subdivisions on every page where they appear.
function subgroup({ group, name }: Variable) {
  if (group === "OpenAI") {
    if (name.endsWith("_DAILY")) return "Daily limits";
    return name.startsWith("ENV_OPENAI_SMS_") ? "Text messages" : "Email";
  }
  if (group === "Text messages") {
    if (name.startsWith("ENV_SMS_LIVE_")) return "Live messages";
    if (/^ENV_SMS_(VERIFY_SERVICE|COUNTRIES|USE_CASES)$/.test(name))
      return "Registration and verification";
    if (/^ENV_SMS_(BUDGET|CURRENCY|PRICE_)/.test(name)) return "Budget and prices";
    if (/_(DAILY|MINUTES|DAYS)$/.test(name)) return "Limits and retention";
    return "Delivery";
  }
  return "";
}

export function VariableList({ items, matches }: { items: Variable[]; matches?: Set<Variable> }) {
  if (!items.length) return <EmptyState title="No settings available" />;
  const sections = [...new Set(items.map(subgroup))];
  return sections.map((title) => {
    const rows = items.filter((item) => subgroup(item) === title);
    return (
      <div
        key={title}
        hidden={matches && !rows.some((item) => matches.has(item))}
        className="variable-list"
      >
        {title && <h4>{title}</h4>}
        <ul className="admin-rows">
          {rows.map((item) => (
            <VariableRow key={item.name} item={item} hidden={!!matches && !matches.has(item)} />
          ))}
        </ul>
      </div>
    );
  });
}

export function useVariables() {
  const { api } = useSession();
  const query = useQuery({ queryKey: ["admin", "variables"], queryFn: api.adminVariables });
  return { query, items: Array.isArray(query.data?.items) ? query.data.items : [] };
}

export function Variables() {
  const { query, items } = useVariables();
  const [search, setSearch] = useState("");
  const [category, setCategory] = useState("");
  const [source, setSource] = useState("");
  const groups = [...new Set(items.map((item) => item.group))];
  const term = search.toLowerCase().trim();
  const matches = new Set(
    items.filter(
      (item) =>
        (!category || item.group === category) &&
        (!source || item.source === source) &&
        [item.name, labelFor(item.name), item.summary, item.group].some((text) =>
          text.toLowerCase().includes(term),
        ),
    ),
  );
  return (
    <State
      pending={query.isPending}
      error={query.isError}
      retry={query.refetch}
      keep={!!query.data}
    >
      <ListFilters
        search={
          <SearchField
            label="Search variables"
            placeholder="Find a setting"
            value={search}
            onChange={setSearch}
          />
        }
        query={search}
        count={Number(!!category) + Number(!!source)}
        fetching={query.isFetching}
        clear={() => {
          setSearch("");
          setCategory("");
          setSource("");
        }}
      >
        <ListFilterField label="Group">
          <select value={category} onChange={(event) => setCategory(event.target.value)}>
            <option value="">All groups</option>
            {groups.map((group) => (
              <option key={group}>{group}</option>
            ))}
          </select>
        </ListFilterField>
        <ListFilterField label="Source">
          <select value={source} onChange={(event) => setSource(event.target.value)}>
            <option value="">All sources</option>
            {[...sources].map(([key, name]) => (
              <option key={key} value={key}>
                {name}
              </option>
            ))}
          </select>
        </ListFilterField>
      </ListFilters>
      <div className="between">
        <small role="status">
          {matches.size} of {items.length} variables
        </small>
        <small>
          Reset removes the saved value and restores the host setting or built-in default.
        </small>
      </div>
      {!matches.size && (
        <EmptyState title={items.length ? "No matching variables" : "No variables available"} />
      )}
      {/* Keep editors mounted so changing filters never drops work in progress. */}
      {groups.map((group) => {
        const rows = items.filter((item) => item.group === group);
        const count = rows.filter((item) => matches.has(item)).length;
        return (
          <div key={group} hidden={!count} className="panel stack" role="group" aria-label={group}>
            <SectionTitle title={group} icon={icons.get(group) ?? Settings2} count={count} />
            <VariableList items={rows} matches={matches} />
          </div>
        );
      })}
    </State>
  );
}
