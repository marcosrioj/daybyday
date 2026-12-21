import { demoQuestions } from "../dev/questions";
import { demoActivity } from "../dev/activity";
import { expect, type BrowserContext } from "@playwright/test";
import type { TaskRecord } from "../src/shared/types/contracts";

export const lists = [
  { id: "demo", title: "Workshop" },
  { id: "books", title: "Reading" },
];
export async function fixtures(
  context: BrowserContext,
  connected = true,
  configured = true,
  { browserNotifications = false } = {},
) {
  // Keep native permission prompts out of unrelated scenarios and visual captures.
  if (!browserNotifications)
    await context.addInitScript(() => Reflect.deleteProperty(window, "Notification"));
  const activity = demoActivity("2026-12-17");
  const questions = demoQuestions("2026-12-17", activity.recordChange);
  const items: TaskRecord[] = [];
  const csrf = "unit-test";
  let occurrencesConfigured = false;
  let occurrencesConnected = false;
  let connectingSchedules = false;
  // Respond entirely in the test context. No Google API or sign-in request leaves the browser.
  await context.route("https://accounts.google.com/**", (route) => {
    const url = new URL(route.request().url());
    const callback = url.searchParams.get("redirect_uri");
    if (!callback || !callback.endsWith("/api/session/google/callback")) return route.abort();
    return route.fulfill({
      contentType: "text/html",
      body: '<a href="' + callback + '?code=demo&state=fixture">Continue as demo owner</a>',
    });
  });
  await context.route("**/api/**", async (route) => {
    const req = route.request();
    const { pathname: path, origin } = new URL(req.url());
    const ok = (json: unknown) => route.fulfill({ json });
    if (req.method() !== "GET" && req.headers()["x-csrf"] !== csrf)
      return route.fulfill({ status: 403 });
    if (path === "/api/session")
      return ok({
        authenticated: true,
        expiresUtc: "2099-01-01T00:00:00Z",
        connected,
        configured,
        occurrencesConfigured,
        occurrencesConnected,
        email: connected ? "owner@example.invalid" : null,
        csrf,
      });
    if (path === "/api/session/google") {
      if (req.method() === "DELETE") {
        connected = false;
        occurrencesConnected = false;
        return ok(true);
      }
      expect(req.method()).toBe("POST");
      const body = req.postDataJSON();
      connectingSchedules = body.taskOccurrences === true;
      if (connectingSchedules) expect(connected).toBe(true);
      else
        expect(body).toEqual(
          configured ? {} : { clientId: "synthetic", clientSecret: "fixture-only" },
        );
      const query = new URLSearchParams({
        redirect_uri: origin + "/api/session/google/callback",
        state: "fixture",
      });
      return ok("https://accounts.google.com/o/oauth2/v2/auth?" + query);
    }
    if (path === "/api/session/google/callback") {
      if (connectingSchedules) {
        occurrencesConnected = true;
        occurrencesConfigured = true;
      } else {
        connected = true;
        configured = true;
      }
      // WebKit cannot fulfil an intercepted request with a 302.
      return route.fulfill({
        contentType: "text/html",
        body: '<meta http-equiv="refresh" content="0; url=/?google=connected">',
      });
    }
    if (path === "/api/oauth/connections") return ok({ items: [] });
    if (path === "/api/oauth/audit") return ok({ items: [] });
    if (path === "/api/mcp-access" && req.method() === "GET")
      return ok({
        enabled: false,
        keyId: null,
        remoteEndpoint: "https://example.invalid",
        scopes: [],
        staticKeyEnabled: true,
        oAuthEnabled: true,
      });
    if (path === "/api/activity" || path.startsWith("/api/questions")) {
      const handler = path === "/api/activity" ? activity : questions;
      const response = await handler(
        new Request(req.url(), {
          method: req.method(),
          headers: req.headers(),
          body: req.postData(),
        }),
      );
      return route.fulfill({ status: response.status, json: await response.json() });
    }
    if (path === "/api/mail/notifications") {
      expect(req.method()).toBe("GET");
      return ok([]);
    }
    // Planning data is local, so it never depends on the Google connection.
    if (path === "/api/planning/calendar") return ok({ connected: true, events: [] });
    if (path === "/api/planning/google-tasks/occurrences")
      return ok({ connected: occurrencesConnected, occurrences: [] });
    if (path.startsWith("/api/planning/google-tasks")) {
      if (req.method() === "GET")
        return ok({
          connected: true,
          lists: connected ? lists : [],
          tasks: connected ? items : [],
        });
      if (req.method() === "POST") {
        const id = "task-" + items.length;
        items.push({ ...req.postDataJSON(), id, etag: '"1"', readOnly: false });
        return ok(id);
      }
      const completion = path.endsWith("/completion");
      const index = items.findIndex((task) => task.id === path.split("/").at(completion ? -2 : -1));
      const item = items[index];
      if (req.method() === "DELETE") {
        expect(req.headers()["if-match"]).toBe(item.etag);
        expect(new URL(req.url()).searchParams.get("listId")).toBe(item.listId);
        items.splice(index, 1);
        return ok(true);
      }
      const body = req.postDataJSON();
      expect(body.etag).toBe(item.etag);
      if (completion) {
        expect(req.method()).toBe("PUT");
        expect(body).toEqual({
          etag: item.etag,
          listId: item.listId,
          dueDate: item.dueDate,
          completed: !item.completed,
        });
      }
      const { recurrence, ...changes } = body;
      items[index] = {
        ...item,
        ...changes,
        ...(recurrence !== undefined && { recurrence: recurrence === "none" ? null : recurrence }),
        etag: JSON.stringify(String(Number(JSON.parse(item.etag)) + 1)),
      };
      return ok(item.id);
    }
    return ok([]);
  });
}

// The server page contract: the rows of one page, whether more follow and how many rows match.
export function pageOf<T>(rows: T[], offset = 0, limit = rows.length) {
  return {
    items: rows.slice(offset, offset + limit),
    hasMore: offset + limit < rows.length,
    total: rows.length,
  };
}
