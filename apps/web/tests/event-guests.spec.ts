import { test, expect } from "@playwright/test";
import { fixtures } from "./fixtures";

test.beforeEach(async ({ context, page }) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date("2026-12-17T16:00:00Z"));
});

test("guests are saved with an event, keep their answers and block a save when one is not an address", async ({
  page,
}) => {
  let events: Record<string, unknown>[] = [];
  const writes: { method: string; body: Record<string, unknown> }[] = [];
  await page.route("**/api/planning/calendar**", async (route) => {
    const request = route.request();
    if (request.method() === "GET") {
      const path = new URL(request.url()).pathname;
      if (path.startsWith("/api/planning/calendar/")) return route.fulfill({ json: events[0] });
      return route.fulfill({ json: { connected: true, events } });
    }
    const draft = request.postDataJSON();
    writes.push({ method: request.method(), body: draft });
    // Like the server, a request that leaves the guests out keeps the saved ones.
    const kept = request.method() === "PUT" ? (events[0].attendees as object[]) : [];
    const guests = (draft.attendees ?? kept).map((guest: { email: string }) => ({
      ...guest,
      ...(guest.email === "ana@example.invalid" && { name: "Ana Souza", response: "accepted" }),
    }));
    events = [
      {
        ...draft,
        etag: '"v1"',
        recurring: false,
        readOnly: false,
        attendeeCount: guests.length,
        attendees: guests,
      },
    ];
    return route.fulfill({ json: draft.id });
  });
  await page.goto("/");
  await page.getByRole("button", { name: "New event", exact: true }).click();
  const editor = page.getByRole("dialog");
  await editor.getByLabel("Title").fill("Planning");
  await editor.getByRole("button", { name: "Detailed" }).click();
  const guests = editor.getByLabel("Guests", { exact: true });
  await guests.fill("ana@example.invalid, not an address");
  await expect(editor.getByRole("alert")).toContainText('"not" is not an email address.');
  await editor.getByRole("button", { name: "Simple" }).click();
  await editor.getByRole("button", { name: "Detailed" }).click();
  await guests.fill("Ana@Example.invalid\nli@example.invalid, ana@example.invalid");
  await expect(editor.getByRole("alert")).toHaveCount(0);
  await page.screenshot({ path: test.info().outputPath("guests.png") });
  await editor.getByRole("button", { name: "Save" }).click();
  await expect.poll(() => writes.length).toBe(1);
  expect(writes[0].body.attendees).toEqual([
    { email: "ana@example.invalid", response: "needsAction", optional: false },
    { email: "li@example.invalid", response: "needsAction", optional: false },
  ]);

  await page
    .getByRole("region", { name: "This week" })
    .getByRole("link", { name: /Planning/ })
    .first()
    .click();
  await page.getByRole("link", { name: "Edit event", exact: true }).click();
  const form = page.getByRole("form", { name: "Event" });
  await form.getByRole("button", { name: "Detailed" }).click();
  await expect(form.getByLabel("Guests", { exact: true })).toHaveValue(
    "ana@example.invalid\nli@example.invalid",
  );

  // A rename alone leaves the guests out of the request.
  await form.getByLabel("Title").fill("Planning, moved");
  await form.getByRole("button", { name: "Save" }).click();
  await expect.poll(() => writes.length).toBe(2);
  expect(writes[1].method).toBe("PUT");
  expect(writes[1].body).not.toHaveProperty("attendees");

  await page.getByRole("link", { name: "Edit event", exact: true }).click();
  await form.getByRole("button", { name: "Detailed" }).click();
  await form.getByLabel("Guests", { exact: true }).fill("ana@example.invalid\nkim@example.invalid");
  await form.getByRole("button", { name: "Save" }).click();
  await expect.poll(() => writes.length).toBe(3);
  expect(writes[2].body.attendees).toEqual([
    { email: "ana@example.invalid", name: "Ana Souza", response: "accepted", optional: false },
    { email: "kim@example.invalid", response: "needsAction", optional: false },
  ]);
});
