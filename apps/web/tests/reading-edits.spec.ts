import { expect, test } from "@playwright/test";
import { fixtures } from "./fixtures";

test("edit dates, JSON, table rows and checklist order in a local answer on a phone", async ({
  page,
  context,
}, info) => {
  await fixtures(context);
  await page.setViewportSize({ width: 360, height: 800 });
  const question = "What do I need for the workshop?";
  const original = [
    "## Supplies",
    "",
    "Room: Cedar",
    "Start: 2026-12-21",
    "",
    "- [ ] Bring chalk",
    "- [x] Reserve a table",
    "",
    "| Material | Delivery |",
    "| --- | --- |",
    "| [ ] Paper | 2026-12-19 |",
    "| [ ] Clay | 2026-12-20 |",
    "",
    'Order {"ref":9007199254740993,"count":2}',
  ].join("\n");
  await page.goto("/#/questions/new");
  const dialog = page.getByRole("dialog");
  await dialog.getByLabel("Question", { exact: true }).fill(question);
  await dialog.getByLabel("Answer (optional)").fill(original);
  await dialog.getByRole("button", { name: "Save question" }).click();
  await page.getByRole("link", { name: question, exact: true }).click();
  const record = page.getByRole("article");
  const button = (name: string) => record.getByRole("button", { name, exact: true });
  const writes: string[] = [];
  page.on("request", (request) => {
    if (request.method() === "PUT") writes.push(request.postDataJSON().answer);
  });
  await button("Edit Start").click();
  const date = record.getByLabel("Change date");
  await date.fill("2026-12-23");
  await button("Save changes").click();
  await expect(record.getByText("2026-12-23", { exact: true })).toBeVisible();
  const grip = button("Reorder list item 1");
  await expect(grip).toBeEnabled();
  await grip.press("ArrowDown");
  await expect(record.getByRole("listitem").first()).toContainText("Reserve a table");
  const paper = record.getByRole("checkbox", { name: /Paper/ });
  await paper.click();
  await expect(paper).toBeChecked();
  await expect(record.getByText("2 of 4 done")).toBeVisible();
  const filter = record.getByRole("textbox", { name: "Filter rows" });
  await filter.fill("Clay");
  await expect(record.getByRole("row")).toHaveCount(2);
  await record.getByRole("cell", { name: "2026-12-20" }).dblclick();
  await expect(button("Save cell")).toHaveCount(0);
  expect(await page.evaluate(() => getSelection()?.toString().trim())).not.toBe("");
  await button("Edit table").click();
  await button("Edit Delivery, row 2").click();
  await date.fill("2026-12-22");
  await button("Save cell").click();
  await expect(record.getByRole("cell", { name: "2026-12-22" })).toBeVisible();
  await filter.fill("");
  await button("Add row").click();
  await record.getByRole("textbox", { name: "Material", exact: true }).fill("Glue");
  await record.getByRole("textbox", { name: "Delivery", exact: true }).fill("2026-12-21");
  await button("Save row").click();
  await expect(record.getByRole("cell", { name: "Glue" })).toBeVisible();
  await button("Remove row 3").click();
  await button("Confirm removal").click();
  await expect(record.getByText("Glue")).toHaveCount(0);
  await button("Edit table").click();
  await button("Edit JSON").click();
  await record.getByLabel("Select JSON value").selectOption("1");
  await page.keyboard.insertText("8");
  await button("Save changes").click();
  await expect(record.getByLabel("JSON data")).toContainText('"count": 8');
  await expect(button("Undo text change")).toBeEnabled();
  const updated = original
    .replace("12-21", "12-23")
    .replace("12-20", "12-22")
    .replace("[ ] Paper", "[x] Paper")
    .replace("- [ ] Bring chalk\n- [x] Reserve a table", "- [x] Reserve a table\n- [ ] Bring chalk")
    .replace('"count":2', '"count":8');
  expect(writes).toHaveLength(7);
  expect(writes.at(-1)).toBe(updated);
  await page.evaluate(() => document.fonts.ready);
  expect(
    await page.locator("html").evaluate((el) => el.scrollWidth - el.clientWidth),
  ).toBeLessThanOrEqual(1);
  await page.evaluate(() => window.scrollTo({ top: 0, behavior: "instant" }));
  await expect(page.getByText("Saved", { exact: true })).toHaveCount(0, { timeout: 10000 });
  await record.screenshot({ path: info.outputPath("reading-answer-mobile.png") });
  await button("Show original").click();
  await expect(record.getByLabel("Original text")).toHaveText(updated);
  await page.reload();
  await expect(paper).toBeChecked();
  await expect(record.getByLabel("JSON data")).toContainText('"count": 8');
  await expect(button("Undo text change")).toHaveCount(0);
  expect(writes).toHaveLength(7);
});
