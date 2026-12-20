import { expect, it } from "vitest";
import { jsonPrefix, prettyJson } from "../src/shared/lib/embedded-json";

it("stops after the outer container even with quotes, brackets and escapes", () => {
  const raw = JSON.stringify([{ note: '"]}, \\', next: ["[", "}", '"'] }, {}, []]);
  expect(jsonPrefix(raw + " and more.")).toBe(raw);
  expect(prettyJson(raw)).toBe(JSON.stringify(JSON.parse(raw), null, 2));
});

it("preserves spelling, order, whitespace in strings and repeated keys", () => {
  const text = '{"id":9999999999999999999,"id":1.2300,"1":[-0,1e+42,"a  b\\u0021"]}';
  expect(prettyJson(jsonPrefix(text)!)).toBe(
    [
      "{",
      '  "id": 9999999999999999999,',
      '  "id": 1.2300,',
      '  "1": [',
      "    -0,",
      "    1e+42,",
      '    "a  b\\u0021"',
      "  ]",
      "}",
    ].join("\n"),
  );
});

it.each(["[x]", "[agenda]", "{notes}", "[1,]", '{"a":}', '{"a":[1}', '{"a":"unfinished}'])(
  "does not treat %s as JSON",
  (text) => expect(jsonPrefix(text)).toBeUndefined(),
);
