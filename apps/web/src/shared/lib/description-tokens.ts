import { Marked, type Token } from "marked";
import { jsonPrefix } from "./embedded-json";

// Use the lexer only. The browser renders a small set of React elements and
// leaves bare addresses to LinkedText, including its existing punctuation rules.
const markdown = new Marked({
  breaks: true,
  tokenizer: {
    url() {
      return undefined;
    },
    table(source) {
      // GFM pads short rows to the header width and drops extra cells. Check
      // the size and shape before asking the default tokenizer to expand it.
      const match = this.rules.block.table.exec(source);
      if (!match) return;
      const columns = (row: string) =>
        row
          .trim()
          .replace(/^\||\|$/g, "")
          .split(/(?<!\\)\|/).length;
      const width = columns(match[2]);
      const rows = match[3]?.trimEnd().split("\n") ?? [];
      if (width > 20 || (rows.length + 1) * width > 1000) return;
      if (rows.some((row) => columns(row) > width)) return;
      return false;
    },
  },
  extensions: [
    {
      name: "pastedList",
      level: "block",
      start: (source) => source.search(/\n(?=(?:•|\[[ xX]\])[ \t]+\S)/),
      tokenizer(source) {
        // Standard Markdown list items parse their own checkbox markers.
        if (!this.lexer.state.top) return;
        const raw = /^(?:(?:•|\[[ xX]\])[ \t]+\S[^\n]*(?:\n|$))+/.exec(source)?.[0];
        if (!raw) return;
        // Give pasted bullets and checkboxes the same semantics as Markdown.
        const bullets = raw.replace(/^•/gm, "-").replace(/^\[/gm, "- [");
        const [list] = this.lexer.blockTokens(bullets, []);
        return { ...list, raw };
      },
    },
    {
      name: "jsonBlock",
      level: "block",
      tokenizer(source) {
        // An object or array can include blank lines that split paragraphs.
        const raw = jsonPrefix(source);
        if (raw && /^[ \t]*(?:\n|$)/.test(source.slice(raw.length)))
          return { type: "code", lang: "json", text: raw, raw };
      },
    },
    {
      name: "json",
      level: "inline",
      start: (source) => source.search(/[{[]/),
      tokenizer(source, tokens) {
        if (source[0] !== "[" && source[0] !== "{") return;
        const previous = tokens.at(-1)?.raw ?? "";
        if (/(?:https?:\/\/|www\.)\S*$/i.test(previous)) return;
        const raw = jsonPrefix(source);
        if (!raw) return;
        // Preserve numeric citations, link labels and reference definitions.
        if (raw[0] === "[") {
          if (/^[([:]/.test(source.slice(raw.length))) return;
          if (
            /^\[\d*\]$/.test(raw) &&
            !/[:=]\s*$/.test(previous) &&
            (previous || source.length !== raw.length)
          )
            return;
        }
        return { type: "json", raw };
      },
    },
  ],
});

export function descriptionTokens(text: string) {
  const tokens = markdown.lexer(text);
  const [first] = tokens;
  if (tokens.every((token) => token.type === "space" || token.type === "def")) return null;
  if (
    tokens.length === 1 &&
    first.type === "paragraph" &&
    first.tokens?.every((token) => token.type === "text")
  )
    return null;
  return tokens;
}

// Only treat a whole run of labelled lines as fields. Retain any formatting
// in the values and avoid mistaking a URL or time for a field.
export function fieldRows(tokens: Token[]) {
  const lines: Token[][] = [[]];
  for (const token of tokens) {
    if (token.type === "br") lines.push([]);
    else lines[lines.length - 1].push(token);
  }
  if (lines.length < 2) return null;

  const rows = [];
  for (const [first, ...rest] of lines) {
    if (first?.type !== "text") return null;
    const match = /^(\p{L}[\p{L}\p{M}\p{N} _.-]{0,47}?)(?:: +| *= *)(.*)$/u.exec(first.text);
    if (!match || (!match[2] && !rest.length)) return null;
    if (match[2]) rest.unshift({ type: "text", raw: match[2], text: match[2] });
    rows.push({ name: match[1], tokens: rest });
  }
  return rows;
}

export function checklistProgress(tokens: Token[]) {
  let checked = 0;
  let total = 0;
  markdown.walkTokens(tokens, (token) => {
    if (token.type === "checkbox") {
      total++;
      if (token.checked) checked++;
    }
  });
  return { checked, total };
}
