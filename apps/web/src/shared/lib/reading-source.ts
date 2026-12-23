import { checklistProgress, descriptionTokens } from "./description-tokens";

// The longest description that the server keeps.
export const  readingLimit = 50_000;

export type ChangeText = (next: string, checkbox?: boolean) => Promise<boolean>;
export type Source = { raw: string; change?: ChangeText };

// Marked counts LF positions. Map them to the original string once so that a
// repeated line, escaped text or mixed line endings never shift a replacement.
export function sourceMap(source: Source) {
  const { raw, change } = source;
  const offsets: number[] = [];
  for (let i = 0; i < raw.length; i++) {
    offsets.push(i);
    if (raw[i] === "\r" && raw[i + 1] === "\n") i++;
  }
  offsets.push(raw.length);
  const normalized = raw.replace(/\r\n?/g, "\n");
  return {
    normalized,
    range(start: number, expected: string): Source | undefined {
      if (start < 0 || !normalized.startsWith(expected, start)) return;
      const first = offsets[start];
      const last = offsets[start + expected.length];
      return {
        raw: raw.slice(first, last),
        change:
          change && ((next, check) => change(raw.slice(0, first) + next + raw.slice(last), check)),
      };
    },
  };
}

export function readDescription(text: string) {
  // Keep a plain text fallback for anything longer.
  if (text.length > readingLimit) return;
  try {
    const tokens = descriptionTokens(text);
    if (!tokens) return;
    const progress = checklistProgress(tokens);
    const mapped = tokens.map((token) => token.raw).join("") === text.replace(/\r\n?/g, "\n");
    return { tokens, progress, mapped };
  } catch {
    return;
  }
}

// A textarea exposes LF even for CRLF input. Retain original line endings in
// unchanged lines, including when editing one property in a multi-line object.
export function restoreBreaks(raw: string, value: string) {
  const endings = raw.match(/\r\n?|\n/g);
  if (!endings) return value;
  let index = 0;
  return value.replace(/\n/g, () => endings[index++] ?? endings[0]);
}

// Only strip uniform quotation prefixes. Lazy continuations or a different
// Markdown interpretation fall back to editing the quote as a whole.
export function quoteSource(
  { raw, change }: Source,
  tokens: { raw: string }[],
): Source | undefined {
  const prefix = raw.match(/^ {0,3}>[ \t]?/)?.[0];
  if (!prefix || !change) return;
  const end = raw.match(/(?:\r\n?|\n)$/)?.[0] ?? "";
  const lines = raw.slice(0, raw.length - end.length).split(/(\r\n?|\n)/);
  if (lines.some((line, i) => !(i % 2) && !line.startsWith(prefix))) return;
  const text = lines.map((line, i) => (i % 2 ? line : line.slice(prefix.length))).join("");
  if (text.replace(/\r\n?/g, "\n") !== tokens.map((token) => token.raw).join("")) return;
  return {
    raw: text,
    change: (next, checkbox) =>
      change(prefix + next.replace(/\r\n?|\n/g, (br) => br + prefix) + end, checkbox),
  };
}
