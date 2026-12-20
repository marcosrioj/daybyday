import type { ReactNode } from "react";

// Web addresses (with a scheme or starting with www.) and email addresses.
const candidate =
  /\b(?:https?:\/\/|www\.)[^\s<>"'`]+|\b[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}\b/gi;
const trailing = /[.,;:!?'"*]+$/;
const pairs: Record<string, string> = { ")": "(", "]": "[", "}": "{" };

// Sentence punctuation and an unmatched closing bracket stay outside the link,
// as in "(see https://example.com/a_(b))." where only the final ")." is text.
function trim(match: string) {
  let text = match;
  for (;;) {
    const stripped = text.replace(trailing, "");
    const last = stripped.at(-1) ?? "";
    const open = pairs[last];
    if (open && stripped.split(open).length < stripped.split(last).length) {
      text = stripped.slice(0, -1);
    } else return stripped;
  }
}

function href(text: string) {
  if (!text.includes("://") && !/^www\./i.test(text)) {
    return text.includes("@") ? "mailto:" + text : null;
  }
  const value = /^www\./i.test(text) ? "https://" + text : text;
  if (!URL.canParse(value)) return null;
  const url = new URL(value);
  // A user name before @ can disguise the real host, so it stays plain text.
  if (!["http:", "https:"].includes(url.protocol) || url.username || url.password) return null;
  return url.href;
}

/** Shows text unchanged, with web and email addresses as links. */
export function LinkedText({ text }: { text: string }) {
  const parts: ReactNode[] = [];
  let at = 0;
  for (const match of text.matchAll(candidate)) {
    const value = trim(match[0]);
    const target = value && href(value);
    if (!target) continue;
    if (match.index > at) parts.push(text.slice(at, match.index));
    parts.push(
      <a
        key={match.index}
        className="text-link"
        href={target}
        target={target.startsWith("mailto:") ? undefined : "_blank"}
        rel="noopener noreferrer"
      >
        {value}
      </a>,
    );
    at = match.index + value.length;
  }
  if (at < text.length) parts.push(text.slice(at));
  return <>{parts}</>;
}
