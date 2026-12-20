import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, expect, it } from "vitest";
import { LinkedText } from "../src/shared/ui/linked-text";

afterEach(cleanup);

function show(text: string) {
  const { container } = render(
    <p>
      <LinkedText text={text} />
    </p>,
  );
  const links = [...container.querySelectorAll("a")].map((a) => [
    a.textContent,
    a.getAttribute("href"),
  ]);
  return { shown: container.textContent, links };
}

it("links web and email addresses without changing the text", () => {
  const text =
    "Agenda: https://example.com/plan?week=2.\nNotes at www.example.org/notes, or ask team@example.com!";
  const { shown, links } = show(text);
  expect(shown).toBe(text);
  expect(links).toEqual([
    ["https://example.com/plan?week=2", "https://example.com/plan?week=2"],
    ["www.example.org/notes", "https://www.example.org/notes"],
    ["team@example.com", "mailto:team@example.com"],
  ]);
  const web = screen.getByRole("link", { name: "https://example.com/plan?week=2" });
  expect(web.getAttribute("target")).toBe("_blank");
  expect(web.getAttribute("rel")).toBe("noopener noreferrer");
  expect(screen.getByRole("link", { name: "team@example.com" }).getAttribute("target")).toBeNull();
});

it("keeps balanced brackets in a link and leaves the closing one outside", () => {
  const text = "(see https://example.com/wiki/Plan_(draft)) and [http://example.net/a]";
  const { shown, links } = show(text);
  expect(shown).toBe(text);
  expect(links.map(([label]) => label)).toEqual([
    "https://example.com/wiki/Plan_(draft)",
    "http://example.net/a",
  ]);
});

it("leaves other schemes and addresses with a user name as plain text", () => {
  const text =
    'javascript:alert(1) ftp://example.com https://example.com@example.net/ <a href="x">';
  const { shown, links } = show(text);
  expect(shown).toBe(text);
  expect(links).toEqual([]);
});

it("never turns part of another scheme into a web or email link", () => {
  const text =
    "ftp://www.example.invalid sftp://user@example.invalid/file git+ssh://host/www.example.invalid and www.example.org";
  expect(show(text)).toEqual({
    shown: text,
    links: [["www.example.org", "https://www.example.org/"]],
  });
});
