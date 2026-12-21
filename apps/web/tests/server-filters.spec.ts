import { expect, test } from "@playwright/test";
import { fixtures } from "./fixtures";

test("question and tag order, and the unanswered count, come from the server", async ({
  context,
  page,
}) => {
  await fixtures(context, false);
  const urls: URL[] = [];
  page.on("request", (request) => {
    const url = new URL(request.url());
    if (url.pathname.startsWith("/api/questions")) urls.push(url);
  });
  await page.goto("/#/questions");
  const rows = page.getByRole("list", { name: "Questions and answers" });
  await expect(rows.getByRole("listitem")).toHaveCount(4);
  // The count covers every matching question, and the header says how many match.
  await expect(page.getByRole("button", { name: /^Unanswered/ })).toContainText("1");
  await expect(page.getByText("4 questions", { exact: true })).toBeVisible();

  await page.getByRole("button", { name: "Filters", exact: true }).click();
  await page.getByLabel("Sort by").selectOption("name");
  await expect(rows.getByRole("listitem").first()).toContainText("How m");
  expect(
    urls.some(
      (url) => url.pathname === "/api/questions" && url.searchParams.get("sort") === "name",
    ),
  ).toBe(true);

  await page.getByRole("button", { name: "Most used" }).click();
  await expect(
    page.getByRole("list", { name: "Tag list" }).getByRole("listitem").first(),
  ).toContainText("work");
  expect(
    urls.some((url) => url.pathname.endsWith("/tags") && url.searchParams.get("sort") === "count"),
  ).toBe(true);
});

test("activity text search runs on the server, keeps the text out of the URL and resets the page", async ({
  context,
  page,
}) => {
  await fixtures(context);
  const requests: { url: URL; search?: string }[] = [];
  page.on("request", (request) => {
    const url = new URL(request.url());
    if (url.pathname === "/api/activity")
      requests.push({ url, search: request.headers()["daybyday-search"] });
  });
  await page.goto("/#/activity");
  const log = page.getByRole("list", { name: "Interaction log" });
  await expect(log.getByRole("listitem").nth(1)).toBeVisible();
  const all = await log.getByRole("listitem").count();
  await page.getByRole("textbox", { name: "Search activity" }).fill("materials");
  await expect(log.getByRole("listitem")).toHaveCount(1);
  await expect(page.getByText("1 entry", { exact: false })).toBeVisible();
  expect(all).toBeGreaterThan(1);
  const searched = requests.filter((request) => request.search === "materials");
  expect(searched.length).toBeGreaterThan(0);
  expect(searched.every((request) => request.url.searchParams.get("offset") === "0")).toBe(true);
  expect(requests.some((request) => request.url.href.includes("materials"))).toBe(false);

  await page.getByRole("textbox", { name: "Search activity" }).fill("no such text");
  await expect(page.getByText("No activity matches these filters.")).toBeVisible();
});
