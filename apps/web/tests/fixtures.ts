import { demoQuestions } from "../dev/questions";
import { demoActivity } from "../dev/activity";
import { demoSearch } from "../dev/search";
import { expect, type BrowserContext } from "@playwright/test";
import type {
  Encryption,
  Integration,
  OpenAiStatus,
  TaskRecord,
} from "../src/shared/types/contracts";

export const lists = [
  { id: "demo", title: "Workshop" },
  { id: "books", title: "Reading" },
];
// The session of one signed-in user. A test spreads over it what it needs.
export const user = {
  authenticated: true,
  expiresUtc: "2099-01-01T00:00:00Z",
  email: "sam@example.invalid",
  csrf: "unit-test",
  role: "user",
  providers: [{ id: "google", name: "Google" }],
};
// One provider as GET /api/integrations lists it.
export const integration = (
  connected: boolean,
  changes: Partial<Integration> = {},
): Integration => ({
  provider: "google",
  name: "Google",
  configured: true,
  connected,
  needsReconnect: false,
  email: connected ? user.email : null,
  connectedUtc: connected ? "2026-12-17T16:00:00Z" : null,
  capabilities: ["tasks", "calendar", "mail", "mail_manage"].map((id) => ({
    id,
    granted: connected,
  })),
  ...changes,
});
// Whether email and text messages can use OpenAI, as GET /api/openai tells it.
export function openAiStatus(ready = false): OpenAiStatus {
  const use = ready
    ? { ready: true, problem: null, model: "gpt-sample", effort: "low" }
    : { ready: false, problem: "openai_key_required", model: null, effort: null };
  return { email: use, sms: use };
}
// The key of the user as GET /api/encryption tells it. A new account has one from the start.
export const encryption = (changes: Partial<Encryption> = {}): Encryption => ({
  encrypted: true,
  changedUtc: null,
  nextChangeUtc: null,
  available: true,
  ...changes,
});
export async function fixtures(
  context: BrowserContext,
  { browserNotifications = false, connected = true, configured = true, role = "user" } = {},
) {
  // Keep native permission prompts out of unrelated scenarios and visual captures.
  if (!browserNotifications)
    await context.addInitScript(() => Reflect.deleteProperty(window, "Notification"));
  const activity = demoActivity("2026-12-17");
  const questions = demoQuestions("2026-12-17", activity.recordChange);
  const items: TaskRecord[] = [];
  const { csrf } = user;
  // Respond entirely in the test context. No provider or sign-in request leaves the browser.
  await context.route("https://accounts.google.com/**", (route) => {
    const url = new URL(route.request().url());
    const callback = url.searchParams.get("redirect_uri");
    if (!callback || !callback.endsWith("/api/session/google/callback")) return route.abort();
    return route.fulfill({
      contentType: "text/html",
      body: '<a href="' + callback + '?code=demo&state=fixture">Continue as demo user</a>',
    });
  });
  await context.route("**/api/**", async (route) => {
    const req = route.request();
    const { pathname: path, origin } = new URL(req.url());
    const ok = (json: unknown) => route.fulfill({ json });
    if (req.method() !== "GET" && req.headers()["x-csrf"] !== csrf)
      return route.fulfill({ status: 403 });
    if (path === "/api/session") return ok({ ...user, role });
    if (path === "/api/integrations") return ok([integration(connected, { configured })]);
    if (path === "/api/integrations/google") {
      expect(req.method()).toBe("DELETE");
      connected = false;
      return ok(true);
    }
    if (path === "/api/integrations/google/connect") {
      expect(req.method()).toBe("POST");
      const query = new URLSearchParams({
        redirect_uri: origin + "/api/session/google/callback",
        state: "fixture",
      });
      return ok("https://accounts.google.com/o/oauth2/v2/auth?" + query);
    }
    if (path === "/api/session/google/callback") {
      connected = true;
      // WebKit cannot fulfil an intercepted request with a 302.
      return route.fulfill({
        contentType: "text/html",
        body: '<meta http-equiv="refresh" content="0; url=/?integration=connected">',
      });
    }
    if (path === "/api/messages")
      return ok({
        accounts: [],
        channels: ["email", "sms"],
        unread: 0,
        needsReview: 0,
        waiting: 0,
        drafts: 0,
        hasHistory: false,
        keepDays: 180,
        unlinkedKeepDays: 7,
        keepingNotice: "2026-12-31",
        email: {
          recipients: 50,
          subjectCharacters: 250,
          bodyCharacters: 16000,
          files: 10,
          fileBytes: 10485760,
        },
        sms: null,
      });
    if (path === "/api/encryption") return ok(encryption());
    if (path === "/api/openai") return ok(openAiStatus(true));
    if (path === "/api/oauth/connections") return ok({ items: [] });
    if (path === "/api/oauth/audit") return ok({ items: [] });
    if (path === "/api/mcp-access/settings" && req.method() === "GET")
      return ok({ rules: "", askDays: 30 });
    if (path === "/api/mcp-access" && req.method() === "GET")
      return ok({
        address: "https://mcp.example.invalid/00000000-0000-4000-8000-000000000001",
        oAuthEnabled: true,
      });
    if (path === "/api/overview/search") {
      const known = await questions(new Request(origin + "/api/questions?limit=100"));
      const { items: answers } = await known.json();
      return ok(demoSearch(new URL(req.url()), { tasks: items, events: [], questions: answers }));
    }
    // Only questions are changed together here, so an undo of several records means them.
    if (
      path === "/api/activity" ||
      path === "/api/planning/history/undo" ||
      path.startsWith("/api/questions")
    ) {
      const handler = path === "/api/activity" ? activity : questions;
      const response = await handler(
        new Request(req.url(), {
          method: req.method(),
          headers: req.headers(),
          body: req.postData(),
        }),
      );
      return route.fulfill({
        status: response.status,
        headers: Object.fromEntries(response.headers),
        json: await response.json(),
      });
    }
    if (path === "/api/messages/notifications") {
      expect(req.method()).toBe("GET");
      return ok([]);
    }
    // Planning data is local, so it never depends on a connected account.
    if (path === "/api/planning/calendar") return ok({ events: [] });
    if (path === "/api/planning/tasks/occurrences") return ok({ occurrences: [] });
    if (path.startsWith("/api/planning/tasks")) {
      if (req.method() === "GET") return ok({ lists, tasks: items });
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
