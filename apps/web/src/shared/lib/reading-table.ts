import type { Token, Tokens } from "marked";
import { delimitedFormat, delimitedRows, delimitedTable } from "./delimited-text";
import { descriptionTokens } from "./description-tokens";
import { readingLimit, restoreBreaks } from "./reading-source";

// Use link labels and formatted text when comparing cells. Editing still uses
// the original Markdown, including destinations and emphasis markers.
export function tableLabel(tokens: Token[]): string {
  return tokens
    .map((token) => {
      switch (token.type) {
        case "strong":
        case "em":
        case "del":
        case "link":
          return token.tokens ? tableLabel(token.tokens) : token.raw;
        case "codespan":
        case "escape":
        case "text":
          return token.text;
        default:
          return token.raw;
      }
    })
    .join("");
}

export type TableBlock = {
  source: string;
  format: "markdown" | "csv" | "tsv";
  pasted?: boolean;
  values: string[][];
};

export type TableChange =
  | { kind: "cell"; row: number; column: number; value: string }
  | { kind: "add"; values: string[] }
  | { kind: "remove"; row: number }
  | { kind: "order"; rows: number[] };

type Line = { fields: string[]; ending: string; prefix?: string; suffix?: string };

// Split only unescaped pipes. Keep the optional outer pipes and padding intact.
function pipeLines(source: string): Line[] {
  const lines: Line[] = [];
  for (const [, text, ending] of source.matchAll(/([^\r\n]*)(\r\n?|\n|$)/g)) {
    if (!text && !ending) break;
    const fields: string[] = [];
    let start = 0;
    for (const part of text.matchAll(/\\.|\|/g)) {
      if (part[0] !== "|") continue;
      fields.push(text.slice(start, part.index));
      start = part.index + 1;
    }
    fields.push(text.slice(start));
    const prefix = fields[0].trim() ? "" : fields.shift() + "|";
    const suffix = fields.length && !fields.at(-1)?.trim() ? "|" + fields.pop() : "";
    lines.push({ fields, prefix, suffix, ending });
  }
  // Keep the alignment rule after the header, even when every data row moves.
  if (lines.length > 1) {
    const [rule] = lines.splice(1, 1);
    lines[0].suffix += lines[0].ending + rule.prefix + rule.fields.join("|") + rule.suffix;
    lines[0].ending = rule.ending;
  }
  return lines;
}

function encode(value: string, separator: string, original = "", pasted = false) {
  if (separator === "|") {
    const leading = original.slice(0, original.length - original.trimStart().length);
    const trailing = original.slice(leading.length + original.trim().length);
    return leading + value.trim().replaceAll("|", "\\|") + trailing;
  }
  return original.startsWith('"') ||
    value.includes(separator) ||
    /["\r\n]/.test(value) ||
    (pasted && /\s/.test(value))
    ? '"' + value.replaceAll('"', '""') + '"'
    : value;
}

function readBack(source: string, { format, pasted }: TableBlock) {
  if (source.length > readingLimit) return null;
  if (format !== "markdown" && !pasted) {
    // A line within a quoted field must not end its enclosing fence.
    if (/^ {0,3}(?:`{3,}|~{3,})[ \t]*$/m.test(source)) return null;
    return delimitedRows(source, format);
  }
  let tokens;
  try {
    tokens = descriptionTokens(source);
  } catch {
    return null;
  }
  if (!tokens || tokens.length !== 1) return null;
  const [token] = tokens;
  if (format === "markdown") {
    if (token.type !== "table") return null;
    const table = token as Tokens.Table;
    return [table.header, ...table.rows].map((row) => row.map((cell) => cell.text));
  }
  if (token.type !== "paragraph" || delimitedFormat(source) !== format) return null;
  return delimitedRows(token.text);
}

const normalized = (text: string) => text.replace(/\r\n?/g, "\n");

/** Use source row numbers, never positions in the filtered or sorted view. */
export function changeTable(block: TableBlock, change: TableChange): string | null {
  const { source, format, values } = block;
  const separator = format === "markdown" ? "|" : format === "csv" ? "," : "\t";
  const lines: Line[] | undefined =
    format === "markdown" ? pipeLines(source) : delimitedTable(source, format)?.original;
  if (!lines || lines.length !== values.length) return null;
  const width = values[0].length;
  if (lines.some((line) => !line.fields.length || line.fields.length > width)) return null;
  const ending = lines[0].ending || source.match(/\r\n?|\n/)?.[0] || "\n";
  const tail = lines.at(-1)!.ending;
  const next = values.map((row) => row.slice());
  const output = lines.slice();
  if (change.kind === "cell") {
    const { row, column, value } = change;
    const line = lines[row];
    if (!line || next[row][column] === undefined) return null;
    if (normalized(next[row][column]) === normalized(value)) return source;
    // GFM displays omitted cells as empty. Pad only the row being edited.
    while (line.fields.length <= column) line.fields.push("");
    next[row][column] = format === "markdown" ? value.trim() : value;
    const original = line.fields[column];
    line.fields[column] = encode(
      restoreBreaks(original + ending, normalized(value)),
      separator,
      original,
      block.pasted,
    );
    if (format === "markdown") {
      if (!line.prefix && !line.fields[0].trim()) line.prefix = "|";
      if (!line.suffix && !line.fields.at(-1)?.trim()) line.suffix = "|";
    }
  } else if (change.kind === "add") {
    if (change.values.length !== width || (next.length + 1) * width > 1000) return null;
    const pipe = format === "markdown";
    next.push(change.values.map((value) => (pipe ? value.trim() : value)));
    output.push({
      fields: change.values.map((value) =>
        pipe
          ? " " + encode(value, separator) + " "
          : encode(normalized(value).replaceAll("\n", ending), separator, "", block.pasted),
      ),
      prefix: pipe ? "|" : "",
      suffix: pipe ? "|" : "",
      ending: "",
    });
  } else if (change.kind === "remove") {
    if (change.row < 1 || !lines[change.row]) return null;
    output.splice(change.row, 1);
    next.splice(change.row, 1);
  } else {
    const { rows } = change;
    if (rows.length !== values.length - 1 || new Set(rows).size !== rows.length) return null;
    for (const [index, row] of rows.entries()) {
      if (row < 1 || !lines[row]) return null;
      output[index + 1] = lines[row];
      next[index + 1] = values[row];
    }
  }
  const updated = output
    .map((line, index) => {
      const end = index === output.length - 1 ? tail : lines[index]?.ending || ending;
      return (line.prefix ?? "") + line.fields.join(separator) + (line.suffix ?? "") + end;
    })
    .join("");

  // Reject edits that would split the table or silently change another cell.
  const parsed = readBack(updated, block);
  if (
    !parsed ||
    parsed.length !== next.length ||
    parsed.some(
      (row, i) =>
        row.length !== width ||
        row.some((value, j) => normalized(value) !== normalized(next[i][j])),
    )
  )
    return null;
  return updated;
}

const collator = new Intl.Collator("en-CA", { numeric: true, sensitivity: "base" });
const number = /^[+-]?(?:\d+(?:\.\d+)?|\.\d+)$/;

export function compareCells(left: string, right: string) {
  const a = left.trim();
  const b = right.trim();
  if (number.test(a) && number.test(b)) {
    const difference = Number(a) - Number(b);
    if (difference) return difference;
  }
  return collator.compare(a, b);
}
