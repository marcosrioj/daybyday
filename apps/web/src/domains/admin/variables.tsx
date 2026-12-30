import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { RotateCcw, Save } from "lucide-react";
import { useSession, useWrite } from "../../providers/session";
import { effortLabel, smsEffortLabel } from "../../platform/openai";
import type { Schema } from "../../shared/types/contracts";
import { ContextHint, State } from "../../shared/ui/controls";

type Variable = Schema["VariableDto"];

const sources = new Map([
  ["database", "Saved here"],
  ["environment", "From the host environment"],
  ["default", "Built-in default"],
]);

// How a choice reads on the page. A value without a label is shown as it is.
const choiceLabels = new Map([
  ["ENV_OPENAI_REASONING", effortLabel],
  ["ENV_OPENAI_SMS_REASONING", smsEffortLabel],
]);

// What an empty value means, where that is not simply nothing.
const placeholders = new Map([["ENV_OPENAI_SMS_MODEL", smsEffortLabel("")]]);

export function VariableRow({ item }: { item: Variable }) {
  const { api } = useSession();
  const { write, busy } = useWrite();
  const [draft, setDraft] = useState<string | null>(null);
  const value = draft ?? item.value;
  const changed = draft !== null && draft !== item.value;
  const id = "variable-" + item.name;
  const label = item.name.replace(/^ENV_/, "").toLowerCase().replaceAll("_", " ");
  return (
    <li className="between">
      <div>
        <h4>
          <label htmlFor={id}>
            <code>{item.name}</code>
          </label>{" "}
          <span className={item.source === "database" ? "badge green" : "badge"}>
            {sources.get(item.source) ?? item.source}
          </span>
        </h4>
        <small>{item.summary}</small>
      </div>
      <div className="actions">
        {item.kind === "flag" ? (
          <select
            id={id}
            aria-label={label}
            value={value}
            disabled={busy}
            onChange={(event) => setDraft(event.target.value)}
          >
            <option value="1">On</option>
            <option value="0">Off</option>
          </select>
        ) : item.kind === "choice" ? (
          <select
            id={id}
            aria-label={label}
            value={value}
            disabled={busy}
            onChange={(event) => setDraft(event.target.value)}
          >
            {item.choices.map((choice) => (
              <option key={choice} value={choice}>
                {choiceLabels.get(item.name)?.(choice) ?? choice}
              </option>
            ))}
          </select>
        ) : item.kind === "count" ? (
          <input
            id={id}
            aria-label={label}
            type="number"
            inputMode="numeric"
            min={item.min}
            max={item.max}
            value={value}
            disabled={busy}
            onChange={(event) => setDraft(event.target.value)}
          />
        ) : (
          <input
            id={id}
            aria-label={label}
            type={item.kind === "address" ? "url" : "text"}
            spellCheck={false}
            maxLength={300}
            placeholder={placeholders.get(item.name) ?? "None"}
            value={value}
            disabled={busy}
            onChange={(event) => setDraft(event.target.value)}
          />
        )}
        <button
          disabled={busy || !changed}
          onClick={() =>
            void write(
              () => api.saveVariable(item.name, value),
              () => setDraft(null),
            )
          }
        >
          <Save />
          Save
        </button>
        <button
          disabled={busy || item.source !== "database"}
          aria-label={`Reset ${label}`}
          onClick={() =>
            void write(
              () => api.resetVariable(item.name),
              () => setDraft(null),
            )
          }
        >
          <RotateCcw />
          Reset
        </button>
      </div>
    </li>
  );
}

export function useVariables() {
  const { api } = useSession();
  const query = useQuery({ queryKey: ["admin", "variables"], queryFn: api.adminVariables });
  return { query, items: Array.isArray(query.data?.items) ? query.data.items : [] };
}

// Every setting an admin changes while DayByDay runs. A saved value wins over the host environment and applies at
// once, without a restart. Reset removes the saved value, so the environment or the built-in default applies again.
export function Variables() {
  const { query, items } = useVariables();
  const groups = [...new Set(items.map((item) => item.group))];
  return (
    <section className="panel stack" aria-label="Variables">
      <div>
        <h2>Variables</h2>
        <p>
          Settings for sign-up, limits, assistant access, provider sync, notices of new email,
          OpenAI and text messages. A change applies at once and is recorded in Activity.
        </p>
      </div>
      <State pending={query.isPending} error={query.isError} retry={query.refetch}>
        {groups.map((group) => (
          <div key={group} className="stack" role="group" aria-label={group}>
            <h3>{group}</h3>
            <ul className="stack">
              {items
                .filter((item) => item.group === group)
                .map((item) => (
                  <VariableRow key={item.name + ":" + item.value + ":" + item.source} item={item} />
                ))}
            </ul>
          </div>
        ))}
      </State>
      <ContextHint>
        Limits count what each person keeps and apply to everyone. 0 removes a limit. A value the
        host environment sets is the starting point until you save one here.
      </ContextHint>
    </section>
  );
}
