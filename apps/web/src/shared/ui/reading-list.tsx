import { useId, useRef, useState, type ReactNode } from "react";
import { ArrowDown, ArrowUp, GripVertical } from "lucide-react";
import type { Token, Tokens } from "marked";
import { childList, listRows, reorderItems, replaceItem } from "../lib/reading-list";
import { EditableBlock } from "./reading-editor";

type Props = {
  token: Tokens.List;
  source: string;
  renderTokens: (tokens: Token[]) => ReactNode;
  onChange?: (next: string, checkbox?: boolean) => Promise<boolean>;
  busy: boolean;
};

// In a loose list Marked puts the checkbox inside the first paragraph.
function content(item: Tokens.ListItem): Token[] {
  const [first, ...rest] = item.tokens;
  if (first?.type === "checkbox") return rest;
  if (first?.type === "paragraph" && first.tokens?.[0]?.type === "checkbox") {
    return [{ ...first, tokens: first.tokens.slice(1) }, ...rest];
  }
  return item.tokens;
}

export function ReadingList({ token, source, renderTokens, onChange, busy }: Props) {
  const id = useId();
  const [controls, setControls] = useState<number>();
  const drag = useRef<{ source: string; index: number } | null>(null);
  const [target, setTarget] = useState<number>();
  const rows = onChange && listRows(source, token);
  const List = token.ordered ? "ol" : "ul";
  const start = token.ordered ? Number(token.start) : undefined;

  if (!rows || !onChange) return <List start={start}>{renderTokens(token.items)}</List>;
  const move = async (from: number, to: number) => {
    if (busy || from === to || !rows[to]) return;
    const next = reorderItems(rows, from, to);
    if (next === source || (await onChange(next))) {
      setControls(undefined);
      requestAnimationFrame(() => document.getElementById(`${id}-move-${to}`)?.focus());
    }
  };

  return (
    <List start={start} className="reading-list">
      {token.items.map((item, index) => {
        const row = rows[index];
        const check = row.check;
        const position = index + 1;
        const children = content(item);
        const change = (body: string, checkbox?: boolean) =>
          onChange(replaceItem(rows, index, body), checkbox);

        const edit = (value: string) =>
          change(
            row.body.slice(0, row.start) + value + row.body.slice(row.start + row.label.length),
          );
        return (
          <li key={index} className={item.task ? "reading-check" : undefined}>
            <div
              className="reading-list-row"
              data-drop={target === index || undefined}
              onDragOver={(event) => {
                if (busy || drag.current?.source !== source) return;
                event.preventDefault();
                event.dataTransfer.dropEffect = "move";
                setTarget(index);
              }}
              onDrop={(event) => {
                if (drag.current?.source !== source) return;
                event.preventDefault();
                void move(drag.current.index, index);
                drag.current = null;
                setTarget(undefined);
              }}
            >
              {check !== undefined && (
                <input
                  type="checkbox"
                  checked={item.checked}
                  disabled={busy}
                  aria-labelledby={`${id}-label-${index}`}
                  aria-label={row.label || `List item ${position}`}
                  onChange={async ({ currentTarget }) => {
                    const body =
                      row.body.slice(0, check) +
                      (currentTarget.checked ? "x" : " ") +
                      row.body.slice(check + 1);
                    await change(body, true);
                    // Disabling a focused checkbox during the write can blur it.
                    requestAnimationFrame(() => {
                      if (document.activeElement === document.body)
                        currentTarget.focus({ preventScroll: true });
                    });
                  }}
                />
              )}

              <EditableBlock
                label={`list item ${position}`}
                context={source}
                kind="line"
                source={row.label ? { raw: row.label, change: edit } : undefined}
                busy={busy}
              >
                <div className="reading-list-label" id={`${id}-label-${index}`}>
                  {renderTokens(children.slice(0, 1))}
                </div>
              </EditableBlock>
              {rows.length > 1 && (
                <div className="reading-list-tools">
                  <button
                    type="button"
                    aria-label={`Reorder list item ${position}`}
                    aria-keyshortcuts="ArrowUp ArrowDown"
                    title="Drag to reorder or use the arrow keys"
                    id={`${id}-move-${index}`}
                    aria-expanded={controls === index}
                    disabled={busy}
                    draggable={!busy}
                    onClick={() => setControls(controls === index ? undefined : index)}
                    onKeyDown={(event) => {
                      if (event.key === "Escape") setControls(undefined);
                      if (event.key === "ArrowUp" || event.key === "ArrowDown") {
                        event.preventDefault();
                        void move(index, index + (event.key === "ArrowUp" ? -1 : 1));
                      }
                    }}
                    onDragStart={(event) => {
                      drag.current = { source, index };
                      event.dataTransfer.effectAllowed = "move";
                      event.dataTransfer.setData(
                        "application/x-daybyday-list-index",
                        String(index),
                      );
                    }}
                    onDragEnd={() => {
                      drag.current = null;
                      setTarget(undefined);
                    }}
                  >
                    <GripVertical aria-hidden />
                  </button>
                  {controls === index && (
                    <>
                      <button
                        type="button"
                        title={`Move list item ${position} up`}
                        disabled={busy || index === 0}
                        onClick={() => move(index, index - 1)}
                      >
                        <ArrowUp aria-hidden />
                      </button>
                      <button
                        type="button"
                        title={`Move list item ${position} down`}
                        disabled={busy || position === rows.length}
                        onClick={() => move(index, index + 1)}
                      >
                        <ArrowDown aria-hidden />
                      </button>
                    </>
                  )}
                </div>
              )}
            </div>
            {children.slice(1).map((child, at) => {
              if (child.type === "list") {
                const block = childList(row.body, children, at + 1);
                if (block)
                  return (
                    <ReadingList
                      key={at}
                      token={child as Tokens.List}
                      source={block.source}
                      renderTokens={renderTokens}
                      onChange={(next, checkbox) => change(block.replace(next), checkbox)}
                      busy={busy}
                    />
                  );
              }
              return renderTokens([child]);
            })}
          </li>
        );
      })}
    </List>
  );
}
