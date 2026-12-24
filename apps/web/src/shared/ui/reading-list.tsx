import { useContext, useId, useRef, useState, type ReactNode } from "react";
import { ArrowDown, ArrowUp, GripVertical } from "lucide-react";
import type { Token, Tokens } from "marked";
import { childList, listRows, reorderItems, replaceItem } from "../lib/reading-list";
import type { ChangeText } from "../lib/reading-source";
import { ReadingCheck, ReadingChecks } from "./reading-check";
import { EditableBlock } from "./reading-editor";

type Props = {
  token: Tokens.List;
  source: string;
  renderTokens: (tokens: Token[]) => ReactNode;
  onChange?: ChangeText;
  busy: boolean;
};

// In a loose list Marked puts the checkbox inside the first paragraph.
function content(item: Tokens.ListItem): { check?: Token; children: Token[] } {
  const [first, ...rest] = item.tokens;
  if (first?.type === "checkbox") return { check: first, children: rest };
  if (first?.type === "paragraph" && first.tokens?.[0]?.type === "checkbox") {
    const [check, ...tokens] = first.tokens;
    return { check, children: [{ ...first, tokens }, ...rest] };
  }
  return { children: item.tokens };
}

export function ReadingList({ token, source, renderTokens, onChange, busy }: Props) {
  const id = useId();
  const { first, set } = useContext(ReadingChecks);
  const [controls, setControls] = useState<number>();
  const drag = useRef<{ source: string; index: number } | null>(null);
  const [target, setTarget] = useState<number>();
  // Some nested lists cannot be edited in place. Their checks still can be set.
  const rows = onChange && listRows(source, token);
  const List = token.ordered ? "ol" : "ul";
  const start = token.ordered ? Number(token.start) : undefined;

  if (!set) return <List start={start}>{renderTokens(token.items)}</List>;
  const move = async (from: number, to: number) => {
    if (!onChange || !rows?.[to] || busy || from === to) return;
    const next = reorderItems(rows, from, to);
    const focused = document.activeElement;
    if (next === source || (await onChange(next))) {
      setControls(undefined);
      // Follow the item, unless the person went on to another control while it was saved.
      requestAnimationFrame(() => {
        if ([document.body, focused].includes(document.activeElement))
          document.getElementById(`${id}-move-${to}`)?.focus();
      });
    }
  };

  return (
    <List start={start} className="reading-list">
      {token.items.map((item, index) => {
        const row = rows?.[index];
        const position = index + 1;
        const { check, children } = content(item);
        const number = check && first.get(check);
        const change =
          rows && onChange && ((body: string) => onChange(replaceItem(rows, index, body)));
        const edit =
          row &&
          change &&
          ((value: string) =>
            change(
              row.body.slice(0, row.start) + value + row.body.slice(row.start + row.label.length),
            ));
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
              {number !== undefined && (
                <ReadingCheck
                  className="reading-mark"
                  checks={[number]}
                  checked={!!item.checked}
                  aria-labelledby={`${id}-label-${index}`}
                  aria-label={row?.label || `List item ${position}`}
                />
              )}
              <EditableBlock
                label={`list item ${position}`}
                context={source}
                kind="line"
                source={row?.label ? { raw: row.label, change: edit } : undefined}
                busy={busy}
              >
                <div className="reading-list-label" id={`${id}-label-${index}`}>
                  {renderTokens(children.slice(0, 1))}
                </div>
              </EditableBlock>
              {rows && rows.length > 1 && (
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
                const block = row && childList(row.body, children, at + 1);
                return (
                  <ReadingList
                    key={at}
                    token={child as Tokens.List}
                    source={block?.source ?? child.raw}
                    renderTokens={renderTokens}
                    onChange={block && change && ((next) => change(block.replace(next)))}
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
