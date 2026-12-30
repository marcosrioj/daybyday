import type { Page } from "@playwright/test";
import { createDemo } from "../dev/demo";
import type { CalendarRecord, SmsStatus, TaskRecord } from "../src/shared/types/contracts";

// Answers a page from the sample records of the demo, which follow the rules of the server. The test can read and change
// them behind the page, as another tab or an assistant would.
export async function demoServer(
  page: Page,
  today: string,
  options?: { messages?: boolean; email?: boolean },
) {
  const handle = createDemo(today, options);
  const writes: { method: string; path: string; body: unknown }[] = [];
  const send = (path: string, method = "GET", body?: unknown, headers?: HeadersInit) =>
    handle(
      new Request("http://127.0.0.1/api/" + path, { method, headers, body: JSON.stringify(body) }),
    );
  await page.route("**/api/**", async (route) => {
    const request = route.request();
    const url = new URL(request.url());
    if (request.method() !== "GET")
      writes.push({
        method: request.method(),
        path: url.pathname + url.search,
        body: request.postDataJSON(),
      });
    const response = await handle(
      new Request(url, {
        method: request.method(),
        headers: request.headers(),
        body: request.postData(),
      }),
    );
    return route.fulfill({
      status: response.status,
      headers: Object.fromEntries(response.headers),
      body: await response.text(),
    });
  });
  return {
    writes,
    async tasks(): Promise<TaskRecord[]> {
      return (await (await send("planning/tasks")).json()).tasks;
    },
    async events(from: string, to: string): Promise<CalendarRecord[]> {
      const range = new URLSearchParams({ from, to, zone: "America/Vancouver" });
      return (await (await send("planning/calendar?" + range)).json()).events;
    },
    // Renames a task without the page knowing.
    async rename(id: string, title: string) {
      const task = (await this.tasks()).find((row) => row.id === id)!;
      const saved = await send("planning/tasks/" + id, "PUT", { ...task, title });
      if (!saved.ok) throw new Error("The sample task was not renamed.");
    },
    async event(id: string): Promise<CalendarRecord> {
      return (await send("planning/calendar/" + id)).json();
    },
    // Another tab writes the description of an event, so its version is a new one.
    async describeEvent(id: string, description: string) {
      const event = await this.event(id);
      const saved = await send("planning/calendar/" + id, "PUT", { ...event, description });
      if (!saved.ok) throw new Error("The sample event was not changed.");
    },
    async deleteEvent(id: string) {
      const { etag } = await this.event(id);
      const gone = await send("planning/calendar/" + id, "DELETE", undefined, { "If-Match": etag });
      if (!gone.ok) throw new Error("The sample event was not deleted.");
    },
    // Starts a conversation of its own about a record with each of these people.
    async text(itemKind: string, itemId: string, people: string[]) {
      const { participants }: SmsStatus = await (await send("messages/sms")).json();
      for (const [index, name] of people.entries()) {
        const number = `604 555 01${30 + participants.length + index}`;
        const draft = { itemKind, itemId, number, name, text: "Do you come?" };
        const saved = await send("messages/drafts", "POST", { sms: draft });
        if (!saved.ok) throw new Error("The sample message was not saved.");
      }
    },
  };
}
