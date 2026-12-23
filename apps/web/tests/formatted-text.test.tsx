import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, expect, it } from "vitest";
import { descriptionTokens } from "../src/shared/lib/description-tokens";
import { FormattedText } from "../src/shared/ui/formatted-text";

afterEach(cleanup);

function show(text: string) {
  return render(<FormattedText title="Description" text={text} />).container;
}

it("distinguishes pasted checklists and bullets from JSON with blank lines", () => {
  const container = show(
    'Packing list\n[ ] Bring paper\n[x] Pack **pencils**\n• Ask Pat\n\n{\n "room": "A",\n\n "items": [1]\n}\n\nSamples: [1]',
  );
  expect(container.querySelectorAll("li")).toHaveLength(3);
  expect(container.querySelectorAll("input:disabled")).toHaveLength(2);
  expect(container.querySelector("li strong")?.textContent).toBe("pencils");
  expect(container.querySelectorAll("details")).toHaveLength(2);
  expect(container.querySelector("details pre")?.textContent).toContain('"room": "A",');
});

it("renders several embedded JSON values without interpreting their strings as Markdown", () => {
  const source = [
    'Before {"note":"**ready** [1]","url":"https://example.org/"} between [42,false] after.',
    "",
    "~~~json",
    '{"id":9007199254740993,"id":42.50}',
    "~~~",
    "",
    "Still **here**.",
  ].join("\r\n");
  const container = show(source);
  const panels = container.querySelectorAll("details");
  expect(panels.length).toBe(3);
  expect(panels[0].querySelector("strong, a")).toBeNull();
  expect(panels[1].querySelector("pre")?.textContent).toBe("[\n  42,\n  false\n]");
  expect(panels[2].querySelector("pre")?.textContent).toBe(
    '{\n  "id": 9007199254740993,\n  "id": 42.50\n}',
  );
  expect([...container.querySelectorAll("p")].map((p) => p.textContent?.trim())).toEqual([
    "Before",
    "between",
    "after.",
    "Still here.",
  ]);
  fireEvent.click(screen.getByRole("button", { name: "Show original" }));
  expect(container.querySelector("pre")?.textContent).toBe(source);
  expect(container.querySelector("details, strong, a")).toBeNull();
  fireEvent.click(screen.getByRole("button", { name: "Show formatted" }));
  expect(container.querySelectorAll("details")).toHaveLength(3);
});

it("presents labelled fields, links and JSON in lists, with plain lines left alone", () => {
  const container = show(
    [
      "Room: Cedar **Hall**",
      "Host: host@example.org",
      'Order: {"quantity":3}',
      "",
      "Start=10 am",
      "End=2 pm",
      "",
      "12:00 Arrive",
      "13:00 Review",
      "",
      "- Samples [1,2,3]",
    ].join("\n"),
  );
  expect(container.querySelectorAll("dl")).toHaveLength(2);
  expect(container.querySelector("dd")?.textContent).toBe("Cedar Hall");
  expect(container.querySelector("dd strong")?.textContent).toBe("Hall");
  expect(container.querySelector("dd a")?.getAttribute("href")).toBe("mailto:host@example.org");
  expect(container.querySelector("dd pre")?.textContent).toContain('"quantity": 3');
  expect(container.querySelector("li pre")?.textContent).toContain("  3");
  expect(container.querySelectorAll("br")).toHaveLength(1);
});

it("keeps an ordinary note, link punctuation, array query parameters and citations intact", () => {
  const text = "See [1] at https://example.org/notes?tags[]=blue, then www.example.net/a_(b).";
  const container = show(text);
  expect(container.querySelector("p")?.textContent).toBe(text);
  expect(container.querySelector("details, button")).toBeNull();
  expect([...container.querySelectorAll("a")].map((link) => link.href)).toEqual([
    "https://example.org/notes?tags[]=blue",
    "https://www.example.net/a_(b)",
  ]);
});

it("keeps standalone references readable and supports labelled links without nesting", () => {
  const container = show("[1]: https://example.org/");
  expect(container.querySelector("a")?.textContent).toBe("https://example.org/");
  cleanup();
  const linked = show(
    "[1](https://example.org/) [**Email**](mailto:a@example.org) [site][home]\n\n[home]: https://example.org/",
  );
  expect(screen.getByRole("link", { name: "1" }).getAttribute("href")).toBe("https://example.org/");
  expect(screen.getByRole("link", { name: "Email" }).getAttribute("target")).toBeNull();
  expect(screen.getByRole("link", { name: "site" }).getAttribute("href")).toBe(
    "https://example.org/",
  );
  expect(linked.querySelector("a a")).toBeNull();
});

it("keeps invalid JSON, code, images and raw HTML inert, including unsafe destinations", () => {
  const container = show(
    [
      'Broken {"a":} and [1,] stay visible.',
      "",
      "`https://example.org/`",
      "",
      "~~~js",
      '{"name":"<script>"}',
      "~~~",
      "",
      "![Banner](https://example.org/banner)",
      "[Local](//example.org) [Relative](/api/session) [Run](javascript:alert(1))",
      "[Data](data:text/html,anything) [Hidden](https://user:pass@example.org/)",
      "[Tracker](ftp://example.org/) [Bad mail](mailto:user@example.org?subject=other)",
      "",
      '<img src="https://example.org" onerror="alert(1)">',
      "<script>alert(1)</script>",
    ].join("\n"),
  );
  expect(container.querySelector("a, details, img, script, iframe")).toBeNull();
  expect(container.textContent).toContain('Broken {"a":} and [1,] stay visible.');
  expect(container.textContent).toContain("<script>alert(1)</script>");
  expect(container.querySelector("pre code")?.textContent).toBe('{"name":"<script>"}');
});

it("renders Markdown, pasted data and labelled fences with column headers", () => {
  const container = show(
    [
      "| Step | Result |\n| --- | ---: |\n| **Print** | ~~Skip~~ |",
      "Item,Count\nPaper,01\nPencil,02",
      '~~~csv\nItem,Cost\n"Roll, large",2.50\n~~~',
      "~~~tsv\nName\tLink\nStudio\thttps://example.org/\n~~~",
      "~~~csv\nName,Room\nUnknown\n~~~",
    ].join("\n\n"),
  );
  expect(container.querySelectorAll("table")).toHaveLength(4);
  expect(container.querySelectorAll('th[scope="col"]')).toHaveLength(8);
  expect(container.querySelector("td del")?.textContent).toBe("Skip");
  expect(container.querySelector("td strong")?.textContent).toBe("Print");
  expect(container.querySelector("td a")?.textContent).toBe("https://example.org/");
  expect(container.querySelector("pre")?.textContent).toBe("Name,Room\nUnknown");
  expect(screen.getByRole("cell", { name: "Roll, large" })).toBeTruthy();
  expect(screen.getByRole("cell", { name: "01" })).toBeTruthy();
});

it("avoids truncated rows and large table expansion, with the source available", () => {
  const container = show(
    "A | B\n---|---\n1|2|extra\n\n" +
      "A|".repeat(40) +
      "\n" +
      "---|".repeat(40) +
      "\n" +
      "x\n".repeat(50),
  );
  expect(container.querySelector("table")).toBeNull();
  expect(container.textContent).toContain("extra");
});

it("shows oversized input in full without interpreting Markdown", () => {
  const text = "## Notes\n" + "a".repeat(200_000);
  const container = show(text);
  expect(container.querySelector("p")?.textContent).toBe(text);
});

it("formats a long record and keeps its parts editable", () => {
  const line = "- 23/12 | [Example — Engineer](https://example.com/jobs/1) — Agent\n";
  const text = "# Log\n\n" + line.repeat(400);
  expect(text.length).toBeGreaterThan(16_384);
  render(<FormattedText text={text} onSave={async () => true} />);
  expect(screen.getByRole("heading", { name: "Log" })).toBeTruthy();
  expect(document.querySelectorAll(".reading-body a")).toHaveLength(400);
  expect(screen.getByRole("button", { name: "Edit heading" })).toBeTruthy();
});

it("limits the search for JSON in a long text with unclosed brackets", () => {
  const started = performance.now();
  expect(descriptionTokens("# Notes\n\n" + "[[".repeat(50_000))).toBeTruthy();
  expect(performance.now() - started).toBeLessThan(5_000);
});
