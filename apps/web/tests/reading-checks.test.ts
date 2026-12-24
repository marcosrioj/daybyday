import { expect, it } from "vitest";
import { setChecks } from "../src/shared/lib/reading-checks";
import { readDescription } from "../src/shared/lib/reading-source";

it.each([
  [
    "code and prose",
    "`[ ]` [x](a) \\[ ] b\n\n```\n- [ ] c\n```\n\n- [ ] one\n- [x] two [ ]\n- [X] three",
  ],
  [
    "JSON",
    '- [ ] one {"a": [ ]}\n\n[ ]\n\n- [x] two\n\n{"b": [\n[ ]\n]}\n\n| a | b |\n|-|-|\n| [ ] | [x][y] |',
  ],
  [
    "several checks on a line",
    "- [ ] - [x] one\n- 1. [ ] two\n\n| a | b |\n|-|-|\n| x [ ] | [ ] |\n| [x] a [ ] | [X] |",
  ],
  [
    "tabs, quotes and CRLF",
    "- a\r\n\t- [ ] one\r\n\t\t> 1. [x] two\r\n> [ ] no\r\n\r\n\t[ ] code\r\n\r\n[ ] three\r\n",
  ],
])("sets exactly one check at a time next to %s", (_, text) => {
  const { checks } = readDescription(text)!;
  expect(checks.length).toBeGreaterThan(1);
  for (const [index, { on }] of checks.entries()) {
    const next = setChecks(text, checks.length, [index], !on)!;
    expect(next).toHaveLength(text.length);
    expect(Array.from(next).filter((char, at) => char !== text[at])).toHaveLength(1);
    const after = readDescription(next)!.checks.map((check) => check.on);
    expect(after).toEqual(checks.map((check, at) => (at === index ? !on : check.on)));
  }
});

it("does not guess when the number of checks is different", () => {
  expect(setChecks("- [ ] one\n\n`[ ]`", 3, [0], true)).toBeUndefined();
});
