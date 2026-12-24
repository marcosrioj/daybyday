import { checklistMarks, descriptionTokens } from "./description-tokens";

const marker = /\[[ xX]\]/g;

// Marked removes indentation, tabs and quote marks from nested blocks, so a token does not tell where its check is in
// the original text. Each check is one of the markers found here, in the same order. When there are more markers than
// checks, such as one in a code sample, write the number of each marker in binary with x and X, and read it back.
function markers(text: string, total: number) {
  const found = Array.from(text.matchAll(marker), ({ index }) => index);
  if (found.length === total) return found;
  const numbers = Array<number>(total).fill(0);
  for (let bit = 1; bit < found.length; bit *= 2) {
    let number = 0;
    const probe = text.replace(marker, () => (number++ & bit ? "[X]" : "[x]"));
    const marks = checklistMarks(descriptionTokens(probe) ?? []);
    if (marks.length !== total) return;
    for (const [index, { mark }] of marks.entries()) if (mark === "X") numbers[index] += bit;
  }
  return numbers.map((number) => found[number]);
}

/** Sets some of the checks that a text shows and keeps every other character. */
export function setChecks(text: string, total: number, checks: number[], on: boolean) {
  const all = markers(text, total);
  if (!all) return;
  const chosen = new Set(checks.map((index) => all[index]));
  return text.replace(marker, (check, at: number) =>
    chosen.has(at) ? (on ? "[x]" : "[ ]") : check,
  );
}
