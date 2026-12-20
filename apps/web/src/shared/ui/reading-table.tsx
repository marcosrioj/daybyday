import { useContext, useId, useRef, useState, type ReactNode } from "react";
import { ArrowDown, ArrowUp, ArrowUpDown, Check, Pencil, Plus, Trash2, X } from "lucide-react";
import type { Tokens } from "marked";
import { changeTable, compareCells, type TableBlock, type TableChange } from "../lib/reading-table";
import type { ChangeText } from "../lib/reading-source";
import { IconButton, SearchField } from "./controls";
import { DatePicker, ReadingRevision } from "./reading-editor";

type TableProps = TableBlock & {
  cells: { content: ReactNode; check?: { offset: number; checked: boolean; label: string } }[][];
  labels?: string[][];
  align?: Tokens.Table["align"];
  onChange?: ChangeText;
  busy: boolean;
};

type Draft = {
  revision?: string | number;
  source: string;
  format: TableBlock["format"];
  change: TableChange;
};
type Sort = { source: string; format: TableBlock["format"]; column: number; descending: boolean };

type EditorProps = {
  name: string;
  value: string;
  busy: boolean;
  dirty: boolean;
  change: (value: string) => void;
  close: () => void;
  save: () => void;
};

function CellEditor({ name, value, busy, dirty, change, close, save }: EditorProps) {
  // A cancelled confirmation or failed request must not be replayed by focus changes.
  const attempted = useRef(false);
  function submit() {
    attempted.current = true;
    save();
  }
  function update(next: string) {
    attempted.current = false;
    change(next);
  }

  return (
    <div
      className="table-cell-editor"
      data-unsaved={dirty || undefined}
      onBlur={(event) => {
        if (busy || attempted.current || event.currentTarget.contains(event.relatedTarget)) return;
        if (event.relatedTarget === null && event.target instanceof HTMLInputElement && !dirty)
          return;
        submit();
      }}
      onKeyDown={(event) => {
        if (event.nativeEvent.isComposing || busy) return;
        if (event.key === "Escape") {
          event.stopPropagation();
          event.preventDefault();
          close();
        } else if (
          event.key === "Enter" &&
          !event.shiftKey &&
          (event.target instanceof HTMLTextAreaElement || event.target instanceof HTMLInputElement)
        ) {
          event.preventDefault();
          submit();
        }
      }}
    >
      <DatePicker text={value} busy={busy} update={update} />
      <textarea
        autoFocus
        rows={2}
        aria-label={name}
        value={value}
        readOnly={busy}
        onChange={(event) => update(event.target.value)}
      />
      <IconButton
        label="Save cell"
        disabled={busy}
        onMouseDown={(event) => event.preventDefault()}
        onClick={submit}
      >
        <Check aria-hidden />
      </IconButton>
      <IconButton
        label="Cancel edit"
        disabled={busy}
        onMouseDown={(event) => event.preventDefault()}
        onClick={close}
      >
        <X aria-hidden />
      </IconButton>
    </div>
  );
}

export function ReadingTable(props: TableProps) {
  const revision = useContext(ReadingRevision);
  const id = useId();
  const { values, cells, source, align, format, pasted, busy, onChange } = props;
  const [query, setQuery] = useState("");
  const [order, setOrder] = useState<Sort>();
  const [editing, setEditing] = useState(false);
  const [draft, setDraft] = useState<Draft>();
  const [error, setError] = useState("");
  const saving = useRef(false);
  const labels = props.labels ?? values;
  const [header] = labels;
  const count = values.length - 1;
  const minimum = format === "markdown" ? 0 : pasted ? 2 : 1;
  const canAdd = (values.length + 1) * header.length <= 1000;
  const filter = query.trim().toLowerCase();
  const rows = Array.from({ length: count }, (_, index) => index + 1).filter(
    (row) => !filter || labels[row].some((value) => value.toLowerCase().includes(filter)),
  );
  const sort = order?.source === source && order.format === format ? order : undefined;
  if (sort) {
    const { column, descending } = sort;
    rows.sort((a, b) => (descending ? -1 : 1) * compareCells(labels[a][column], labels[b][column]));
  }
  const stale =
    !!draft &&
    (draft.revision !== revision ||
      draft.source !== source ||
      draft.format !== format ||
      !onChange);
  const change = stale ? undefined : draft?.change;
  const locked = busy || !!draft;
  const dirty =
    change?.kind === "cell"
      ? change.value !== values[change.row][change.column]
      : change?.kind === "add" && change.values.some(Boolean);

  function edit(next?: TableChange) {
    setError("");
    setDraft(next && { source, format, change: next, revision });
    if (!next && change?.kind === "cell") {
      const cell = id + "-" + change.row + "-" + change.column;
      requestAnimationFrame(() => {
        if (document.activeElement === document.body)
          document.getElementById(cell)?.focus({ preventScroll: true });
      });
    }
  }

  async function save(next: TableChange, checkbox = false) {
    if (!onChange || busy || saving.current || stale) return;
    const updated = changeTable(props, next);
    if (updated === null) {
      setError("This change would break the table. Check the values or edit the original text.");
      return;
    }
    saving.current = true;
    try {
      if (updated === source || (await onChange(updated, checkbox))) {
        edit();
        if (updated !== source)
          setOrder(checkbox && sort ? { ...sort, source: updated } : undefined);
        if (next.kind === "add") setQuery("");
      }
    } finally {
      saving.current = false;
    }
  }

  function renderCell(row: number, column: number) {
    const field = header[column] || "Column " + (column + 1);
    const name = row ? field + ", row " + row : "column " + (column + 1) + " heading";
    const value = values[row][column];
    const { content, check } = cells[row][column];
    const start = () => edit({ kind: "cell", row, column, value });
    const active = sort?.column === column;
    const SortIcon = active ? (sort.descending ? ArrowDown : ArrowUp) : ArrowUpDown;
    const Tag = row ? "td" : "th";
    const current =
      change?.kind === "cell" && row === change.row && column === change.column ? change : null;
    function cycle() {
      setError("");
      setOrder(
        active && sort.descending ? undefined : { source, format, column, descending: active },
      );
    }

    return (
      <Tag
        key={column}
        id={id + "-" + row + "-" + column}
        tabIndex={-1}
        scope={row ? undefined : "col"}
        data-align={align?.[column]}
        aria-sort={!row && active ? (sort.descending ? "descending" : "ascending") : undefined}
        onClick={(event) => {
          if (!row && !locked && !(event.target as Element).closest("a, button, input, textarea"))
            cycle();
        }}
        onDoubleClick={(event) => {
          if (
            onChange &&
            row &&
            !locked &&
            !(event.target as Element).closest("a, button, input, label, textarea")
          )
            start();
        }}
      >
        {current ? (
          <CellEditor
            name={name}
            value={current.value}
            busy={busy}
            dirty={!!dirty}
            change={(value) => edit({ ...current, value })}
            close={() => edit()}
            save={() => void save(current)}
          />
        ) : (
          <>
            {check && (
              <label className="table-check">
                <input
                  type="checkbox"
                  aria-label={check.label.trim() ? check.label.trim() + ", " + name : name}
                  checked={check.checked}
                  disabled={!onChange || locked}
                  onChange={async ({ currentTarget }) => {
                    const next =
                      value.slice(0, check.offset) +
                      (currentTarget.checked ? "x" : " ") +
                      value.slice(check.offset + 1);
                    await save({ kind: "cell", row, column, value: next }, true);
                    requestAnimationFrame(() => {
                      if (document.activeElement === document.body)
                        currentTarget.focus({ preventScroll: true });
                    });
                  }}
                />
              </label>
            )}
            {content}
            {!row && (
              <IconButton
                label={"Sort by " + field}
                className="icon table-sort"
                disabled={locked}
                onClick={cycle}
              >
                <SortIcon aria-hidden />
              </IconButton>
            )}
            {editing && onChange && (
              <IconButton label={"Edit " + name} disabled={locked} onClick={start}>
                <Pencil aria-hidden />
              </IconButton>
            )}
          </>
        )}
      </Tag>
    );
  }

  return (
    <div className="reading-grid">
      <fieldset className="table-controls" disabled={locked} aria-label="Table controls">
        <SearchField
          label="Filter rows"
          placeholder="Filter rows"
          value={query}
          onChange={setQuery}
        />
        {filter && (
          <small role="status">
            {rows.length} of {count}
          </small>
        )}
        {onChange && (
          <>
            {sort && (
              <button
                type="button"
                disabled={locked || !!filter || rows.every((row, index) => row === index + 1)}
                onClick={() => void save({ kind: "order", rows })}
              >
                Save order
              </button>
            )}
            <button
              type="button"
              disabled={locked}
              aria-pressed={editing}
              onClick={() => setEditing(!editing)}
            >
              <Pencil aria-hidden />
              Edit table
            </button>
            <button
              type="button"
              disabled={locked || !canAdd}
              onClick={() => edit({ kind: "add", values: header.map(() => "") })}
            >
              <Plus aria-hidden />
              Add row
            </button>
          </>
        )}
      </fieldset>
      {!!filter && sort && onChange && <small>Clear the filter to save the order.</small>}
      {error && <div role="alert">{error}</div>}
      {stale && !busy && (
        <div role="alert" data-unsaved>
          The table changed. Review the latest values before editing again.
          {draft.change.kind === "cell" && <pre>{draft.change.value}</pre>}
          {draft.change.kind === "add" && <pre>{draft.change.values.join("\n")}</pre>}
          <button type="button" onClick={() => edit()}>
            Discard draft
          </button>
        </div>
      )}
      {change?.kind === "add" && (
        <div
          className="table-add"
          data-unsaved={dirty || undefined}
          onKeyDown={(event) => {
            if (busy || event.nativeEvent.isComposing) return;
            if (event.key === "Escape") {
              event.stopPropagation();
              event.preventDefault();
              edit();
            } else if (event.key === "Enter" && event.target instanceof HTMLInputElement) {
              event.preventDefault();
              if (dirty) void save(change);
            }
          }}
        >
          {header.map((field, column) => (
            <label key={column}>
              {field || "Column " + (column + 1)}
              <input
                autoFocus={!column}
                readOnly={busy}
                value={change.values[column]}
                onChange={(event) =>
                  edit({ kind: "add", values: change.values.with(column, event.target.value) })
                }
              />
            </label>
          ))}
          <div className="table-controls">
            <button
              type="button"
              className="primary"
              disabled={!dirty || busy}
              onClick={() => void save(change)}
            >
              Save row
            </button>
            <button type="button" disabled={busy} onClick={() => edit()}>
              Cancel
            </button>
          </div>
        </div>
      )}
      <div className="reading-table" tabIndex={0} role="region" aria-label="Data table">
        <table>
          <thead>
            <tr>
              {header.map((_, column) => renderCell(0, column))}
              {editing && onChange && <th scope="col">Actions</th>}
            </tr>
          </thead>
          <tbody>
            {rows.map((row) => (
              <tr key={row}>
                {header.map((_, column) => renderCell(row, column))}
                {editing && onChange && (
                  <td>
                    {change?.kind === "remove" && row === change.row ? (
                      <div className="table-controls">
                        <button
                          type="button"
                          disabled={busy}
                          className="danger"
                          onClick={() => void save(change)}
                        >
                          Confirm removal
                        </button>
                        <button type="button" autoFocus disabled={busy} onClick={() => edit()}>
                          Cancel
                        </button>
                      </div>
                    ) : (
                      <IconButton
                        label={"Remove row " + row}
                        disabled={locked || count <= minimum}
                        onClick={() => edit({ kind: "remove", row })}
                      >
                        <Trash2 aria-hidden />
                      </IconButton>
                    )}
                  </td>
                )}
              </tr>
            ))}
          </tbody>
        </table>
        {!rows.length && (
          <div className="table-empty">{filter ? "No matching rows." : "No rows yet."}</div>
        )}
      </div>
    </div>
  );
}
