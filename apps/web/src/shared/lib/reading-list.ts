import type { Token, Tokens } from "marked";

type Row = {
  body: string;
  separator: string;
  ordinal?: string;
  check?: number;
  start: number;
  label: string;
};

const lines = (text: string) => text.split(/(?<=\n)|(?<=\r)(?!\n)/);
const breaks = (text: string) => text.split("\n").length - 1;

// Marked normalizes newlines, de-indents child lists and sees pasted checkboxes
// as Markdown bullets. Verify each span against the token before enabling edits.
export function listRows(source: string, list: Tokens.List): Row[] | undefined {
  const raw = lines(source);
  const first = list.raw.split("\n", 1)[0];
  const head = raw[0].replace(/[\r\n]+$/, "");
  if (!head.endsWith(first)) return;
  const indent = head.slice(0, head.length - first.length);
  if (indent.trim()) return;

  const rows: Row[] = [];
  let cursor = 0;
  for (const [index, item] of list.items.entries()) {
    const end = index === list.items.length - 1 ? raw.length : cursor + breaks(item.raw);
    const original = raw.slice(cursor, end).join("");
    cursor = end;
    const canonical = original
      .trimEnd()
      .split(/\r\n?|\n/)
      .map((line) => (line.startsWith(indent) ? line.slice(indent.length) : line))
      .join("\n")
      .replace(/^•/, "-")
      .replace(/^\[/, "- [");
    if (canonical !== item.raw.trimEnd()) return;

    const body = original.replace(/(?:\r\n?|\n)\s*$/, "");
    const marker = /^[ \t]*(?:[-+*•]|(\d{1,9})[.)])(?:[ \t]+|(?=[\r\n]|$))/.exec(body);
    const prefix = marker?.[0].length ?? 0;
    const task = item.task && /^\[([ xX])\][ \t]+/.exec(body.slice(prefix));
    if (!marker && !task) return;
    if (item.task && (!task || (task[1] !== " ") !== item.checked)) return;
    const start = prefix + (task ? task[0].length : 0);
    const label = body
      .slice(start)
      .split(/[\r\n]/, 1)[0]
      .trimEnd();
    rows.push({
      body,
      separator: original.slice(body.length),
      ordinal: marker?.[1],
      check: task ? prefix + 1 : undefined,
      start,
      label,
    });
  }
  return rows;
}

export function replaceItem(rows: Row[], index: number, body: string) {
  return rows.map((row, i) => (i === index ? body : row.body) + row.separator).join("");
}

export function reorderItems(rows: Row[], from: number, to: number) {
  const order = [...rows];
  order.splice(to, 0, ...order.splice(from, 1));
  return order
    .map(({ body, ordinal }, index) => {
      const slot = rows[index];
      // Ordered markers and gaps belong to the position. Move the whole item,
      // including its nested blocks, adjusting indentation at e.g. 9 -> 10.
      if (ordinal && slot.ordinal && ordinal !== slot.ordinal) {
        const difference = slot.ordinal.length - ordinal.length;
        body = body.replace(/\d+/, slot.ordinal);
        if (difference) {
          body = body.replace(/^( +)/gm, (spaces, offset) =>
            offset === 0 ? spaces : " ".repeat(Math.max(0, spaces.length + difference)),
          );
        }
      }
      return body + slot.separator;
    })
    .join("");
}

// Locate a child by line count, including identical siblings and code examples.
// Its listRows pass will independently check the de-indented source.
export function childList(body: string, tokens: Token[], index: number) {
  const raw = lines(body);
  const start = tokens.slice(0, index).reduce((n, token) => n + breaks(token.raw), 0);
  const end = start + breaks(tokens[index].raw.trimEnd()) + 1;
  if (!start || end > raw.length) return;
  return {
    source: raw.slice(start, end).join(""),
    replace: (next: string) => raw.slice(0, start).join("") + next + raw.slice(end).join(""),
  };
}
