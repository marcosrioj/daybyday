import { test, expect } from "@playwright/test";
import { fixtures } from "./fixtures";

test("question selection edits only the reviewed tags and clears on filters", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await page.goto("/");
  const button = (name: string) => page.getByRole("button", { name, exact: true });
  await button("Knowledge").click();
  const select = page.getByRole("checkbox", { name: "Select this page" });
  await select.check();
  const unanswered = page.getByRole("button", { name: /^Unanswered/ });
  await unanswered.click();
  await expect(select).not.toBeChecked();
  await expect(button("Edit tags")).toHaveCount(0);
  await unanswered.click();
  await page.getByRole("checkbox", { name: /Select How should I group/ }).check();
  await page.getByRole("checkbox", { name: /Select Which projects/ }).check();
  await button("Edit tags").click();
  const dialog = page.getByRole("dialog");
  const input = dialog.getByRole("combobox", { name: "Tags" });
  await input.fill("wor");
  await dialog.getByRole("option", { name: /^work/ }).click();
  await input.fill("studio");
  await button("Add tags (2)").click();
  await expect(button("Filter by studio")).toHaveCount(2);
  await expect(button("Filter by work")).toHaveCount(4);
  await expect(select).not.toBeChecked();
  await select.check();
  await button("Edit tags").click();
  await button("Remove tags").click();
  await input.fill("studio");
  await button("Remove tags (2)").click();
  await expect(dialog).toHaveCount(0);
  await expect(button("Filter by studio")).toHaveCount(0);
  await expect(button("Filter by work")).toHaveCount(4);
  await button("Undo · Tags changed on 2 questions").click();
  await expect(button("Filter by studio")).toHaveCount(2);
  await expect(page.getByText("Tags changed on 2 questions")).toHaveCount(0);
  await page.setViewportSize({ width: 360, height: 700 });
  await select.check();
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(360);
});

test("question routes restore the current record without exposing drafts or replaying edits", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await page.goto("/#/questions");
  await page.getByRole("link", { name: /^How should I group/ }).click();
  await expect(page).toHaveURL(/#\/questions\/view\/[\w-]+$/);
  const view = page.url();
  await page.getByRole("link", { name: "Edit question" }).click();
  await expect(page).toHaveURL(view + "/edit");
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Edit question");
  await expect(page.getByRole("dialog")).toHaveCount(0);
  await page.getByLabel("Answer (optional)").fill("Draft stays private");
  expect(page.url()).not.toContain("Draft");
  await page.goBack();
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Question details");
  await page.goForward();
  await expect(page.getByLabel("Answer (optional)")).toHaveValue(/Group stops/);
  await page.goto(view.replace("/view/", "/edit/"));
  await expect(page).toHaveURL(view + "/edit");
  await expect(page.getByLabel("Answer (optional)")).toHaveValue(/Group stops/);
  await page.goto(view.replace("/view/", "/delete/"));
  await page.reload();
  await expect(page.getByRole("dialog", { name: "Delete question" })).toContainText(
    "How should I group",
  );
  await page.getByRole("dialog").getByRole("button", { name: "Cancel" }).click();
  await expect(page).toHaveURL(view);
  await page.goto("/#/questions/bulk/tags");
  await page.reload();
  await expect(page).toHaveURL(/#\/questions$/);
  await expect(page.getByRole("dialog")).toHaveCount(0);
});

test("activity search stays local and the append route restores the interaction", async ({
  context,
  page,
}) => {
  await fixtures(context);
  const requests: string[] = [];
  page.on("request", (request) => requests.push(request.url()));
  await page.goto("/#/activity");
  await page.getByRole("textbox", { name: "Search activity" }).fill("materials");
  const log = page.getByRole("list", { name: "Interaction log" });
  await expect(log.getByRole("listitem")).toHaveCount(1);
  await log.getByRole("button").click();
  await expect(page).toHaveURL(/#\/activity\/view\/[\w-]+$/);
  await page.locator("summary").click();
  await expect(page).toHaveURL(/#\/activity\/append\/[\w-]+$/);
  await page.reload();
  await expect(page.getByRole("textbox", { name: "Details", exact: true })).toBeVisible();
  await expect(page.getByRole("dialog")).toContainText("Prepare the workshop materials.");
  expect(requests.some((url) => url.includes("materials"))).toBe(false);
});
