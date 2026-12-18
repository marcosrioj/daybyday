import { useState, type PropsWithChildren } from "react";
import { X } from "lucide-react";
import { IconButton } from "./controls";

// Key each row by identity and revision. A refresh must never select a new revision.
export function useRowSelection<T>(rows: T[], scope: string, key: (row: T) => string) {
  const [state, setState] = useState({ scope, keys: new Set<string>() });
  const has = (row: T) => state.scope === scope && state.keys.has(key(row));
  const selected = rows.filter(has);
  const visibleKeys = new Set(selected.map(key));
  if (state.scope !== scope || visibleKeys.size < state.keys.size) {
    // Drop hidden selections before rendering the new page, even if filters are later undone.
    setState({ scope, keys: visibleKeys });
  }

  function toggle(row: T) {
    const keys = new Set(state.keys);
    if (!keys.delete(key(row))) keys.add(key(row));
    setState({ scope, keys });
  }

  return {
    selected,
    has,
    toggle,
    total: rows.length,
    clear: () => setState({ scope, keys: new Set() }),
    selectAll: () => setState({ scope, keys: new Set(rows.map(key)) }),
  };
}

type CheckProps = {
  label: string;
  checked: boolean;
  onChange: () => void;
  disabled?: boolean;
};

export function RowCheck({ label, ...props }: CheckProps) {
  return (
    <label className="row-check" title={label}>
      <input type="checkbox" aria-label={label} {...props} />
    </label>
  );
}

type BarProps = {
  selection: {
    selected: unknown[];
    total: number;
    selectAll: () => void;
    clear: () => void;
  };
  label: string;
  disabled?: boolean;
};

export function SelectionBar({
  selection,
  label,
  disabled,
  children,
}: PropsWithChildren<BarProps>) {
  const { total, selected, selectAll, clear } = selection;
  if (!total) return null;
  const count = selected.length;
  const all = count === total;
  return (
    <div className="actions selection-bar" data-selected={count > 0 || undefined}>
      <label className="check">
        <input
          type="checkbox"
          ref={(node) => {
            if (node) node.indeterminate = count > 0 && !all;
          }}
          checked={all}
          onChange={all ? clear : selectAll}
          disabled={disabled}
        />
        {label}
      </label>
      <small role="status">
        {count} of {total} selected
      </small>
      {count > 0 && (
        <>
          {children}
          <IconButton label="Clear selection" disabled={disabled} onClick={clear}>
            <X />
          </IconButton>
        </>
      )}
    </div>
  );
}
