import { expect, test, type Page } from "@playwright/test";
import { fixtures } from "./fixtures";

async function fits(page: Page) {
  await page.evaluate(() => document.fonts.ready);
  for (const area of [page.locator("html"), page.getByRole("main")]) {
    expect(await area.evaluate((el) => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1);
  }
}

const rows = (page: Page) => page.getByRole("list", { name: "Questions and answers" });
const tagRegion = (page: Page) => page.getByRole("region", { name: "Browse and manage tags" });

test("Knowledge is the one place for questions and tags", async ({ context, page }) => {
  await fixtures(context);
  await page.goto("/#/questions");
  const menu = page.getByRole("navigation", { name: "Main" });
  await expect(menu.getByRole("button", { name: "Knowledge", exact: true })).toBeVisible();
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Knowledge");
  // The page says what the knowledge base is made of, without opening a hint.
  await expect(page.getByRole("heading", { name: "Questions and answers" })).toBeVisible();
  await expect(
    page.getByText(/^Your knowledge base, with one answer per question\./),
  ).toBeVisible();
  await expect(menu.getByRole("button", { name: "Tags", exact: true })).toHaveCount(0);
  await expect(page.getByRole("link", { name: "Manage tags" })).toHaveCount(0);

  const tags = tagRegion(page);
  await expect(tags.getByRole("listitem")).toHaveCount(5);
  await expect(tags.getByRole("button", { name: "#work · 3 questions" })).toBeVisible();
  await expect(tags.getByRole("button", { name: "#errands · 1 question" })).toBeVisible();
  await expect(tags.getByRole("listitem").first()).toContainText("errands");
  await tags.getByRole("button", { name: "Most used" }).click();
  await expect(tags.getByRole("listitem").first()).toContainText("work");

  // Every tag keeps view, rename and delete next to its name.
  const work = tags.getByRole("group", { name: "Actions · work" });
  await expect(work.getByRole("link", { name: "View tag · work" })).toBeVisible();
  await expect(work.getByRole("link", { name: "Edit tag · work" })).toBeVisible();
  await expect(work.getByRole("button", { name: "Delete tag · work" })).toBeVisible();
  await work.getByRole("link", { name: "View tag · work" }).click();
  await expect(page).toHaveURL(/#\/questions\/tag\/view\/[\da-f-]{36}$/);
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Tag details");
  await expect(page.getByRole("article")).toContainText("3 questions");

  // The same address style serves a tag that no longer exists in the menu.
  await page.goto("/#/tags");
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Today");
});

test("the search finds Knowledge by its name and by what it keeps", async ({ context, page }) => {
  await fixtures(context);
  await page.goto("/");
  await expect(page.getByRole("button", { name: "Knowledge", exact: true })).toBeVisible();
  for (const term of ["knowl", "Questions"]) {
    await page.keyboard.press("Control+k");
    const dialog = page.getByRole("dialog", { name: "Search" });
    await dialog.getByRole("combobox").fill(term);
    const pages = dialog.getByRole("navigation", { name: "Go to page" }).getByRole("button");
    await expect(pages).toHaveText(["Knowledge"]);
    await pages.click();
    await expect(page).toHaveURL(/#\/questions$/);
    await page.goto("/#/today");
  }
});

test("answered, unanswered and tagged questions are easy to tell apart", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await page.goto("/#/questions");
  const unanswered = page.getByRole("button", { name: /^Unanswered/ });
  await expect(unanswered).toContainText("1");
  await expect(unanswered).toHaveAttribute("aria-pressed", "false");
  await expect(page.getByText("4 questions", { exact: true })).toBeVisible();

  const open = rows(page).getByRole("listitem").filter({ hasText: "Which projects" });
  await expect(open.getByText("Unanswered", { exact: true })).toBeVisible();
  await expect(open).toHaveAttribute("data-kind", "unanswered");
  const done = rows(page).getByRole("listitem").filter({ hasText: "How should I group errands" });
  await expect(done.getByText("Answered", { exact: true })).toBeVisible();
  await expect(done).toHaveAttribute("data-kind", "answered");

  await unanswered.click();
  await expect(unanswered).toHaveAttribute("aria-pressed", "true");
  await expect(rows(page).getByRole("listitem")).toHaveCount(1);
  await page.getByRole("button", { name: "Clear filters" }).click();
  await expect(rows(page).getByRole("listitem")).toHaveCount(4);

  await tagRegion(page)
    .getByRole("button", { name: /^#planning · / })
    .click();
  await expect(page.getByRole("button", { name: "Remove filter planning" })).toBeVisible();
  await expect(rows(page).getByRole("listitem")).toHaveCount(2);
  await expect(tagRegion(page).getByRole("button", { name: /^#planning · / })).toHaveAttribute(
    "aria-pressed",
    "true",
  );
  await page.getByRole("button", { name: "Remove filter planning" }).click();
  await expect(rows(page).getByRole("listitem")).toHaveCount(4);
});

test("rows keep every field and fit the viewport on phone, tablet and desktop", async ({
  context,
  page,
}, info) => {
  await fixtures(context);
  const first = () => rows(page).getByRole("listitem").first();
  const sizes = [
    { width: 360, height: 760, name: "phone" },
    { width: 820, height: 1000, name: "tablet" },
    { width: 1440, height: 900, name: "desktop" },
  ];
  const heights: number[] = [];
  for (const { width, height, name } of sizes) {
    await page.setViewportSize({ width, height });
    await page.goto("/#/questions");
    await expect(first()).toBeVisible();
    await expect(first().getByRole("link", { name: /^View question/ })).toBeVisible();
    await expect(first().getByRole("link", { name: /^Edit question|^Add answer/ })).toBeVisible();
    await expect(first().getByRole("button", { name: /^Delete question/ })).toBeVisible();
    await expect(first().getByText(/^Updated via/)).toBeVisible();
    await expect(
      first()
        .getByRole("button", { name: /^Filter by/ })
        .first(),
    ).toBeVisible();
    await fits(page);
    heights.push((await first().boundingBox())!.height);
    await page.screenshot({ path: info.outputPath("questions-" + name + ".png") });
  }
  // The same four rows take less room as the screen widens, never more.
  expect(heights[1]).toBeLessThanOrEqual(heights[0]);
  expect(heights[2]).toBeLessThanOrEqual(heights[1]);
  // Even on a phone a row stays compact enough to show several questions at once.
  expect(heights[0]).toBeLessThan(190);
});

test("on a phone the tag panel opens from one button and closes after a choice", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await page.setViewportSize({ width: 360, height: 760 });
  await page.goto("/#/questions");
  const toggle = page.getByRole("button", { name: "Browse tags" });
  const tags = tagRegion(page);
  await expect(tags).toBeHidden();
  await toggle.click();
  await expect(tags).toBeVisible();
  await expect(page.getByRole("button", { name: "Hide tags" })).toHaveAttribute(
    "aria-expanded",
    "true",
  );
  for (const control of ["View tag · focus", "Edit tag · focus"])
    await expect(tags.getByRole("link", { name: control })).toBeVisible();
  await expect(tags.getByRole("button", { name: "Delete tag · focus" })).toBeVisible();
  await fits(page);
  await tags.getByRole("button", { name: /^#focus · / }).click();
  await expect(tags).toBeHidden();
  await expect(page.getByRole("button", { name: "Browse tags" })).toContainText("#focus");
  await expect(rows(page).getByRole("listitem")).toHaveCount(1);
});
