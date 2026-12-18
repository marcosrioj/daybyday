import { useEffect, useState } from "react";

export function useSearchTerm(input: string) {
  const [term, setTerm] = useState(input);
  useEffect(() => {
    const timeout = window.setTimeout(() => setTerm(input.trim()), 250);
    return () => window.clearTimeout(timeout);
  }, [input]);
  return input.trim() ? term : "";
}

export function parseTags(tags: string[], input: string) {
  const next = new Set(tags);
  for (const value of input.split(",")) {
    const tag = tagName(value);
    if (!tag) continue;
    if (tag.length > 48) return { error: "Keep each tag within 48 characters." };
    if (!/^[\p{L}\p{Nd} ._-]+$/u.test(tag))
      return { error: "Use letters, numbers, spaces, dots, underscores or hyphens." };
    next.add(tag);
    if (next.size > 12) return { error: "Choose up to 12 tags." };
  }
  return { tags: [...next] };
}

// Keep completed tags when a pasted list ends with a partial name.
export function pendingTags(input: string) {
  const start = input.lastIndexOf(",") + 1;
  return { prefix: input.slice(0, start), term: input.slice(start) };
}

// Selecting a tag in "calls #work" should preserve "calls" as a text filter.
export function questionSearch(input: string) {
  const match = /(?:^|\s)#([^#]*)$/u.exec(input);
  return match ? { prefix: input.slice(0, match.index).trim(), term: match[1] } : undefined;
}

export function tagName(value: string) {
  return value.trim().replace(/^#\s*/, "").normalize("NFC").toLowerCase();
}
