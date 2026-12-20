import { createContext, useContext, useRef, useState, type ReactNode } from "react";
import { Pencil } from "lucide-react";
import { jsonPrefix } from "../lib/embedded-json";
import { dateInputType, dateRanges, replaceDateValue } from "../lib/reading-date";
import { restoreBreaks, type Source } from "../lib/reading-source";

export const ReadingRevision = createContext<string | number | undefined>(undefined);

type Props = {
  source?: Source;
  context?: string;
  label: string;
  kind?: "text" | "line" | "json";
  busy: boolean;
  children: ReactNode;
};

// Match scalar values in already validated JSON by position. A name or a
// parsed object alone can't distinguish duplicate keys or preserve large IDs.
function properties(json: string) {
  const scalar = /("(?:[^"\\]|\\.)*")\s*:\s*("(?:[^"\\]|\\.)*"|[-+\d.eE]+|true|false|null)/g;
  return Array.from(json.matchAll(scalar), (match) => ({
    name: match[1],
    start: match.index + match[0].length - match[2].length,
    end: match.index + match[0].length,
  }));
}

export function DatePicker({
  text,
  busy,
  update,
}: {
  text: string;
  busy: boolean;
  update: (next: string) => void;
}) {
  const [chosen, setChosen] = useState(0);
  const dates = dateRanges(text);
  if (!dates.length) return null;
  const index = Math.min(chosen, dates.length - 1);
  const current = dates[index];
  return (
    <div className="reading-dates">
      {dates.length > 1 && (
        <select
          aria-label="Select date to edit"
          disabled={busy}
          value={index}
          onChange={(e) => setChosen(Number(e.target.value))}
        >
          {dates.map(({ text }, i) => (
            <option key={i} value={i}>
              {i + 1}. {text}
            </option>
          ))}
        </select>
      )}
      <label>
        Change date
        <input
          type={dateInputType(current.text) ?? "text"}
          disabled={busy}
          value={current.text.replace(" ", "T")}
          step={current.text.length === 19 ? 1 : undefined}
          onChange={(e) => {
            const replacement = replaceDateValue(current.text, e.target.value);
            update(
              text.slice(0, current.start) +
                replacement +
                text.slice(current.start + current.text.length),
            );
          }}
        />
      </label>
    </div>
  );
}

export function EditableBlock({ source, context, label, busy, kind = "text", children }: Props) {
  const revision = useContext(ReadingRevision);
  const [edit, setEdit] = useState<{
    original: string;
    context?: string;
    value: string;
    revision: typeof revision;
  }>();
  const button = useRef<HTMLButtonElement>(null);
  const field = useRef<HTMLTextAreaElement>(null);
  const change = source?.change;
  if (!source || !change) return children;
  const { raw } = source;
  const normalized = raw.replace(/\r\n?/g, "\n");
  const start = () => {
    if (!busy) setEdit({ original: raw, context, value: normalized, revision });
  };

  function close() {
    setEdit(undefined);
    requestAnimationFrame(() => button.current?.focus({ preventScroll: true }));
  }

  if (!edit)
    return (
      <div
        className="reading-editable"
        onDoubleClick={(event) => {
          if (!(event.target as Element).closest("a, button, summary, input, textarea, select"))
            start();
        }}
      >
        <div>{children}</div>
        <button
          ref={button}
          type="button"
          className="icon reading-pencil"
          disabled={busy}
          aria-label={"Edit " + label}
          title={"Edit " + label}
          onClick={start}
        >
          <Pencil aria-hidden />
        </button>
      </div>
    );

  const value = edit.value;
  const stale = revision !== edit.revision || raw !== edit.original || context !== edit.context;
  const invalid = kind === "json" && jsonPrefix(value.trim()) !== value.trim();
  const message = stale
    ? "This record changed. Copy your draft and cancel to review the saved text."
    : invalid
      ? "Enter a valid JSON object or array."
      : kind === "line" && value.includes("\n")
        ? "Keep this value on one line."
        : !value.trim()
          ? "Enter a value. Use the full editor to clear the text."
          : "";
  const fields = kind === "json" && !message ? properties(value) : [];
  const dirty = value !== normalized;
  async function save() {
    if (message || busy || !change || !dirty) return;
    if (await change(restoreBreaks(raw, value))) close();
  }

  return (
    <div className="reading-editor" data-unsaved={dirty || undefined}>
      {fields.length > 0 && (
        <select
          aria-label="Select JSON value"
          value=""
          disabled={busy}
          onChange={(event) => {
            const property = fields[Number(event.target.value)];
            field.current?.focus();
            field.current?.setSelectionRange(property.start, property.end);
          }}
        >
          <option value="" disabled>
            Select a value to edit
          </option>
          {fields.map(({ name }, index) => (
            <option key={index} value={index}>
              {index + 1}. {name}
            </option>
          ))}
        </select>
      )}
      <DatePicker
        text={value}
        busy={busy || stale}
        update={(next) => setEdit({ ...edit, value: next })}
      />
      <textarea
        ref={field}
        autoFocus
        aria-label={label}
        aria-invalid={!!message}
        spellCheck={kind !== "json"}
        rows={Math.min(12, Math.max(kind === "line" ? 1 : 3, value.split("\n").length))}
        value={value}
        disabled={busy}
        onChange={(event) => setEdit({ ...edit, value: event.target.value })}
        onKeyDown={(event) => {
          if (event.nativeEvent.isComposing) return;
          if (event.key === "Escape") {
            event.stopPropagation();
            close();
          }
          if (event.key === "Enter" && (kind === "line" || event.ctrlKey || event.metaKey)) {
            event.preventDefault();
            void save();
          }
        }}
      />
      {message && <small role="alert">{message}</small>}
      <div className="actions">
        <button
          type="button"
          className="primary"
          onClick={() => void save()}
          disabled={busy || !!message || !dirty}
        >
          Save changes
        </button>
        <button type="button" onClick={close} disabled={busy}>
          Cancel
        </button>
      </div>
    </div>
  );
}
