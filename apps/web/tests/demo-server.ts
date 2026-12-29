import type { Page } from "@playwright/test";
import { createDemo } from "../dev/demo";
import type { CalendarRecord, TaskRecord } from "../src/shared/types/contracts";

// Answers a page from the sample records of the demo, which follow the rules of the server. The test can read and change
// them behind the page, as another tab or an assistant would.
export async function demoServer(page: Page, today: string, options?: { messages: boolean }) {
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
  };
}
