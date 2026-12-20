import type { ReactNode } from "react";

// Web addresses (with a scheme or starting with www.) and email addresses.
const email = /[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}/;
const address = new RegExp(`^(?:mailto:)?(${email.source})$`, "i");
// Consume the whole address before checking its scheme. Otherwise ftp://www.example.com
// could turn into a different, clickable HTTPS address.
const candidate = new RegExp(
  /\b(?:[a-z][a-z0-9+.-]*:\/\/|www\.)[^\s<>"'`]+/.source + `|\\b${email.source}\\b`,
  "gi",
);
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

export function linkTarget(text: string) {
  const mail = address.exec(text);
  if (mail) return "mailto:" + mail[1];
  if (!/^(?:https?:\/\/|www\.)/i.test(text) || /[\s\\]/.test(text)) return null;
  const value = /^www\./i.test(text) ? "https://" + text : text;
  if (!URL.canParse(value)) return null;
  const url = new URL(value);
  // A user name before @ can disguise the real host, so it stays plain text.
  if (!["http:", "https:"].includes(url.protocol) || url.username || url.password) return null;
  return url.href;
}

export function TextLink({ target, children }: { target: string; children: ReactNode }) {
  return (
    <a
      className="text-link"
      href={target}
      title={target}
      target={target.startsWith("mailto:") ? undefined : "_blank"}
      rel="noopener noreferrer"
    >
      {children}
    </a>
  );
}

/** Shows text unchanged, with web and email addresses as links. */
export function LinkedText({ text }: { text: string }) {
  const parts: ReactNode[] = [];
  let at = 0;
  for (const match of text.matchAll(candidate)) {
    const value = trim(match[0]);
    const target = value && linkTarget(value);
    if (!target) continue;
    if (match.index > at) parts.push(text.slice(at, match.index));
    parts.push(
      <TextLink key={match.index} target={target}>
        {value}
      </TextLink>,
    );
    at = match.index + value.length;
  }
  if (at < text.length) parts.push(text.slice(at));
  return <>{parts}</>;
}
