import { expect, test, type Page, type TestInfo } from "@playwright/test";
import { fixtures } from "./fixtures";

const trail = (page: Page) => page.getByRole("navigation", { name: "Breadcrumb" });
const activity = (page: Page) => page.getByRole("region", { name: "Activity", exact: true });
const answer = "Keep the first hour of each weekday free for focused work.";

async function checkWidth(page: Page) {
  await page.evaluate(() => document.fonts.ready);
  for (const area of [page.locator("html"), page.getByRole("main")]) {
    expect(await area.evaluate((el) => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1);
  }
}

async function followUpdate(
  page: Page,
  info: TestInfo,
  kind: "question" | "tag",
  value: string,
  note: string,
) {
  const details = page.url();
  const id = details.split("/").at(-1);
  const history = activity(page);
  const dialog = page.getByRole("dialog", { name: "Interaction details" });
  await history.getByText("Update " + kind, { exact: true }).click();
  await expect(dialog.locator("ins").getByText(value, { exact: true })).toBeVisible();
  await expect(dialog).toContainText(kind + "=" + id);
  await dialog.getByText("Add details", { exact: true }).click();
  await dialog.getByLabel("Details", { exact: true }).fill(note);
  await dialog.getByRole("button", { name: "Add to log" }).click();
  await expect(dialog.getByText(note)).toBeVisible();
  await page.keyboard.press("Escape");
  await expect(page).toHaveURL(details);
  await expect(history).toContainText(note);
  await expect(page.getByText("Saved", { exact: true })).toHaveCount(0, { timeout: 7500 });
  await checkWidth(page);
  await page.screenshot({ path: info.outputPath(kind + "-details.png"), fullPage: true });

  await page.goto("/#/activity");
  const filter = page.getByLabel("Search this activity page");
  await filter.fill(note);
  await page.getByRole("list", { name: "Interaction log" }).getByText(note).click();
  const open = dialog.getByRole("link", { name: "View " + kind });
  await expect(open).toBeVisible();
  const interaction = page.url();
  await open.click();
  await expect(page).toHaveURL(interaction + "/" + kind + "/view/" + id);
  await expect(history).toContainText(note);
  await expect(history).not.toContainText("Move the workshop");
  await trail(page).getByRole("link", { name: "Interaction" }).click();
  await expect(page).toHaveURL(interaction);
  await expect(dialog).toBeVisible();
  await page.keyboard.press("Escape");
  await expect(filter).toHaveValue(note);
}

test("question row actions preserve selection and drafts, and activity links back to the same answer", async ({
  page,
  context,
}, info) => {
  await fixtures(context, false);
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto("/#/questions");
  const title = "When do I prefer to do focused work?";
  const select = page.getByRole("checkbox", { name: "Select " + title });
  await select.check();
  await page.getByRole("button", { name: "Delete question · " + title }).click();
  const dialog = page.getByRole("dialog");
  await expect(dialog).toContainText(title);
  await expect(dialog.getByRole("button", { name: "Cancel" })).toBeFocused();
  await page.keyboard.press("Escape");
  await expect(select).toBeChecked();
  await expect(page).toHaveURL(/#\/questions$/);

  const edit = page.getByRole("link", { name: "Edit question · " + title });
  await edit.press("Enter");
  const field = page.getByLabel("Answer (optional)");
  await field.fill(answer);
  const prompts: string[] = [];
  page.once("dialog", async (prompt) => {
    prompts.push(prompt.message());
    await prompt.dismiss();
  });
  await trail(page).getByRole("link", { name: "Questions", exact: true }).click();
  expect(prompts).toHaveLength(1);
  await expect(field).toHaveValue(answer);
  const tags = page.getByRole("combobox", { name: "Tags" });
  await tags.focus();
  await expect(tags).toHaveAttribute("aria-expanded", "true");
  await tags.press("Escape");
  await expect(tags).toHaveAttribute("aria-expanded", "false");
  await expect(field).toHaveValue(answer);
  await page.getByRole("button", { name: "Save changes" }).click();
  await expect(page).toHaveURL(/#\/questions$/);
  await expect(select).not.toBeChecked();
  await page.getByRole("link", { name: "View question · " + title }).click();
  await expect(page.getByRole("article")).toContainText(answer);
  await expect(activity(page)).toContainText("Update question");
  const details = page.url();
  await page
    .getByRole("article")
    .getByRole("link", { name: /focus$/ })
    .click();
  await expect(page).toHaveURL(/#\/questions\/view\/[\da-f-]+\/tag\/view\/[\da-f-]+$/);
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Tag details");
  await page.getByRole("article").getByRole("link", { name: title }).click();
  await expect(page).toHaveURL(details);
  await followUpdate(page, info, "question", answer, "Confirmed the morning routine.");
});

test("renaming a tag keeps its ID, linked questions, filtered list and exact history", async ({
  page,
  context,
}, info) => {
  await fixtures(context, false, false);
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto("/#/questions");
  const search = page.getByLabel("Find a tag");
  const tags = page.getByRole("region", { name: "Browse and manage tags" });
  await search.fill("plan");
  await expect(tags.getByRole("link", { name: "View tag · errands" })).toHaveCount(0);
  const view = tags.getByRole("link", { name: "View tag · planning" });
  await view.press("Enter");
  await expect(page).toHaveURL(/#\/questions\/tag\/view\/[\da-f-]{36}$/);
  const details = page.url();
  const article = page.getByRole("article");
  const errands = article.getByRole("link", { name: /How should I group errands/ });
  await expect(errands).toBeVisible();
  await article.getByRole("link", { name: "Edit tag", exact: true }).click();
  await expect(page).toHaveURL(details + "/edit");
  const name = page.getByLabel("Tag name", { exact: true });
  await expect(name).toHaveValue("planning");
  await name.fill("Planning ahead");
  await page.getByRole("button", { name: "Save changes" }).click();
  await expect(page).toHaveURL(details);
  await expect(article).toContainText("planning ahead");
  await expect(activity(page)).toContainText("Update tag");
  await expect(activity(page)).not.toContainText("Update question");
  await expect(article.getByRole("link", { name: /Which projects/ })).toBeVisible();

  await errands.click();
  await expect(page).toHaveURL(/#\/questions\/tag\/view\/[\da-f-]+\/question\/view\/[\da-f-]+$/);
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Question details");
  await expect(article).toContainText("planning ahead");
  await expect(activity(page)).toContainText("Update question");
  await expect(activity(page)).not.toContainText("Update tag");
  await trail(page).getByRole("link", { name: "Tag details" }).click();
  await expect(page).toHaveURL(details);
  await trail(page).getByRole("link", { name: "Questions", exact: true }).click();
  await expect(search).toHaveValue("plan");
  await tags.getByRole("link", { name: "View tag · planning ahead" }).click();
  await expect(page).toHaveURL(details);
  await followUpdate(page, info, "tag", "planning ahead", "Reviewed both linked questions.");
});

test("a filtered question list follows a shared tag renamed through question details", async ({
  page,
  context,
}) => {
  await fixtures(context, false);
  await page.goto("/#/questions");
  const search = page.getByLabel("Search questions and answers");
  await search.fill("group");
  const title = page.getByRole("link", { name: "How should I group errands?", exact: true });
  await expect(
    page.getByRole("list", { name: "Questions and answers" }).getByRole("listitem"),
  ).toHaveCount(1);
  await page.getByRole("button", { name: "Filter by planning" }).click();
  await expect(page.getByRole("button", { name: "Remove filter planning" })).toBeVisible();
  await title.click();
  const article = page.getByRole("article");
  await article.getByRole("link", { name: "planning", exact: true }).click();
  await article.getByRole("link", { name: "Edit tag", exact: true }).click();
  await page.getByLabel("Tag name", { exact: true }).fill("weekly plans");
  await page.getByRole("button", { name: "Save changes" }).click();
  await expect(article.getByRole("heading", { name: "#weekly plans" })).toBeVisible();
  await trail(page).getByRole("link", { name: "Question details" }).click();
  await expect(article.getByRole("link", { name: "weekly plans", exact: true })).toBeVisible();
  await page.goBack();
  await expect(page).toHaveURL(/#\/questions$/);
  await expect(search).toHaveValue("group");
  await expect(page.getByRole("button", { name: "Remove filter weekly plans" })).toBeVisible();
  await expect(title).toBeVisible();
});

test("the phone editor keeps a tag draft on cancellation and deletion leaves the questions intact", async ({
  page,
  context,
}, info) => {
  await fixtures(context, false);
  const writes: string[] = [];
  page.on("request", (request) => {
    if (request.method() !== "GET") writes.push(request.method());
  });
  await page.setViewportSize({ width: 320, height: 720 });
  await page.emulateMedia({ colorScheme: "dark", reducedMotion: "reduce" });
  await page.goto("/#/questions");
  await page.getByRole("button", { name: "Browse tags" }).click();
  const edit = page.getByRole("link", { name: "Edit tag · work" });
  await edit.press("Enter");
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Edit tag");
  const name = page.getByLabel("Tag name", { exact: true });
  await name.fill("team planning");
  await checkWidth(page);
  await page.getByRole("button", { name: "Delete", exact: true }).click();
  await expect(page).toHaveURL(/\/edit\/delete$/);
  const dialog = page.getByRole("dialog");
  await expect(dialog).toContainText("work");
  await expect(dialog).toContainText("3");
  await page.screenshot({ path: info.outputPath("tag-delete-mobile.png") });
  await dialog.getByRole("button", { name: "Cancel" }).click();
  await expect(name).toHaveValue("team planning");
  await page.getByRole("button", { name: "Cancel" }).click();
  await expect(edit).toBeFocused();
  expect(writes).toHaveLength(0);

  await page.getByRole("button", { name: "Delete tag · work" }).click();
  await expect(page).toHaveURL(/#\/questions$/);
  await dialog.getByRole("button", { name: "Confirm deletion" }).click();
  await expect(edit).toHaveCount(0);
  expect(writes).toEqual(["DELETE"]);
  await page.goto("/#/questions");
  await expect(
    page.getByRole("list", { name: "Questions and answers" }).getByRole("listitem"),
  ).toHaveCount(4);
  await expect(page.getByRole("button", { name: "Filter by work" })).toHaveCount(0);
  await expect(page.getByRole("button", { name: "Filter by planning" })).toHaveCount(2);
  await page.goto("/#/activity");
  await page.getByRole("list", { name: "Interaction log" }).getByText("Delete tag").click();
  await dialog.getByRole("link", { name: "View tag" }).click();
  await expect(page.getByRole("article")).toContainText("Tag unavailable");
  await expect(activity(page)).toContainText("Delete tag");
  await checkWidth(page);
});

test("a tag cannot be deleted after another tab changes its linked questions", async ({
  page,
  context,
}) => {
  await fixtures(context, false);
  await page.goto("/#/questions");
  await page.getByRole("button", { name: "Delete tag · planning" }).click();
  const dialog = page.getByRole("dialog");
  const confirm = dialog.getByRole("button", { name: "Confirm deletion" });
  await expect(confirm).toBeEnabled();

  const other = await context.newPage();
  await other.goto("/#/questions");
  await other.getByRole("link", { name: /^Edit question · How should I group errands/ }).click();
  await other.getByRole("button", { name: "Remove tag planning" }).click();
  // Commit the edit between reviewing the count and the server receiving the deletion.
  await page.route("**/api/questions/tags/**", async (route) => {
    if (route.request().method() === "DELETE") {
      await other.getByRole("button", { name: "Save changes" }).click();
      await expect(other).toHaveURL(/#\/questions$/);
    }
    await route.fallback();
  });
  await confirm.click();
  await expect(confirm).toBeDisabled();
  await expect(dialog).toContainText("This item changed");
  await other.close();
  await dialog.getByRole("button", { name: "Cancel" }).click();
  await page.getByRole("link", { name: "View tag · planning" }).click();
  await expect(page.getByRole("article")).toContainText("Which projects");
  await expect(page.getByRole("article")).not.toContainText("How should I group errands");
});

test("a duplicate name leaves the tag draft and both existing tags intact", async ({
  page,
  context,
}) => {
  await fixtures(context, false);
  await page.goto("/#/questions");
  await page.getByRole("link", { name: "Edit tag · planning" }).click();
  const field = page.getByLabel("Tag name", { exact: true });
  await field.fill("Work");
  await page.getByRole("button", { name: "Save changes" }).click();
  await expect(page.getByRole("article")).toContainText("already exists");
  await expect(field).toHaveValue("Work");
  await page.getByRole("button", { name: "Cancel" }).click();
  await expect(page.getByRole("link", { name: "View tag · planning" })).toBeVisible();
  await expect(page.getByRole("link", { name: "View tag · work" })).toBeVisible();
});
