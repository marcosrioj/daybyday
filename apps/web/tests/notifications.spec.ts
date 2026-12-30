import { expect, test, type Page } from "@playwright/test";
import { newEvent } from "../src/domains/planning/calendar";
import { createItem } from "../src/domains/planning/items";
import type { MessageNotification } from "../src/shared/types/contracts";
import { fixtures, lists } from "./fixtures";

const task = {
  id: "9437fd5a-3573-4a8d-8ed2-46fc844fd01f",
  kind: "record",
  channel: "email",
  messageId: null,
  threadId: null,
  itemKind: "task",
  title: "Pick up the workshop supplies",
  itemId: "supplies",
  listId: lists[0].id,
  createdUtc: "2026-12-17T19:45:00Z",
  read: false,
} satisfies MessageNotification;
const event = {
  id: "7bfbb403-467f-4088-a6ac-d08adaf5c5a2",
  kind: "record",
  channel: "email",
  messageId: null,
  threadId: null,
  itemKind: "event",
  title: "Open studio",
  itemId: "studio",
  listId: null,
  createdUtc: "2026-12-17T19:52:00Z",
  read: false,
} satisfies MessageNotification;

declare global {
  interface Window {
    browserNotices: {
      permission: NotificationPermission;
      prompts: number;
      focused: boolean;
      shown: { title: string; options: NotificationOptions }[];
      click: () => void;
    };
  }
}

async function notifications(
  page: Page,
  notices: MessageNotification[],
  permission: NotificationPermission | "unsupported" | "mobile" = "granted",
  replies: NotificationPermission[] = [],
) {
  await fixtures(page.context(), { browserNotifications: true });
  await page.addInitScript(
    ({ permission, replies }) => {
      if (permission !== "mobile")
        Object.defineProperty(navigator, "serviceWorker", { value: undefined });
      if (permission === "unsupported") {
        Reflect.deleteProperty(window, "Notification");
        return;
      }
      const browser: Window["browserNotices"] = {
        permission: permission === "mobile" ? "granted" : permission,
        prompts: 0,
        focused: false,
        shown: [],
        click() {},
      };
      window.browserNotices = browser;
      if (permission === "mobile") {
        ServiceWorkerRegistration.prototype.showNotification = async (title, options = {}) => {
          browser.shown.push({ title, options });
        };
      }
      window.focus = () => {
        browser.focused = true;
      };
      class DesktopNotification extends EventTarget {
        static get permission() {
          return browser.permission;
        }
        static async requestPermission() {
          browser.prompts++;
          browser.permission = replies.shift() ?? "default";
          return browser.permission;
        }
        onclick: ((event: Event) => void) | null = null;
        constructor(title: string, options: NotificationOptions) {
          super();
          if (permission === "mobile") throw new TypeError("Use a service worker");
          browser.shown.push({ title, options });
          browser.click = () => {
            const click = new Event("click");
            this.onclick?.(click);
            this.dispatchEvent(click);
          };
        }
        close() {}
      }
      Object.defineProperty(window, "Notification", { value: DesktopNotification });
    },
    { permission, replies },
  );
  const state = { notices, failLoad: false, failRead: false, writes: [] as string[][] };
  await page.route("**/api/messages/notifications", (route) => {
    expect(route.request().method()).toBe("GET");
    return state.failLoad ? route.fulfill({ status: 503 }) : route.fulfill({ json: state.notices });
  });
  await page.route("**/api/messages/notifications/read", (route) => {
    const request = route.request();
    expect(request.method()).toBe("PUT");
    expect(request.headers()["x-csrf"]).toBe("unit-test");
    const { ids } = request.postDataJSON();
    state.writes.push(ids);
    if (state.failRead) return route.fulfill({ status: 503 });
    state.notices = state.notices.map((item) =>
      ids.includes(item.id) ? { ...item, read: true } : item,
    );
    return route.fulfill({ json: true });
  });
  const bell = page.getByRole("button", { name: "Notifications", exact: true });
  const dialog = page.getByRole("dialog", { name: "Notifications" });
  const shown = () => page.evaluate(() => window.browserNotices.shown);
  const prompts = () => page.evaluate(() => window.browserNotices.prompts);
  return { state, bell, dialog, shown, prompts };
}

for (const mobile of [false, true]) {
  test(`mail notifications open the created ${mobile ? "event on mobile" : "task on desktop"}`, async ({
    page,
  }, info) => {
    const { state, bell, dialog } = await notifications(page, [event, task]);
    await page.setViewportSize(mobile ? { width: 360, height: 800 } : { width: 1440, height: 900 });
    await page.emulateMedia({ colorScheme: mobile ? "dark" : "light", reducedMotion: "reduce" });
    await page.clock.setFixedTime(new Date("2026-12-17T20:00:00Z"));
    const tasks = [
      { ...createItem(lists[0], "2026-12-18", task.title), id: task.itemId, etag: '"v1"' },
    ];
    await page.route("**/api/planning/tasks", (route) => route.fulfill({ json: { lists, tasks } }));
    await page.route("**/api/planning/calendar/studio", (route) =>
      route.fulfill({
        json: { ...newEvent("2026-12-19", event.title), id: event.itemId, etag: '"v1"' },
      }),
    );
    await page.goto("/");
    await expect(bell.locator('[aria-label="2 unread notifications"]')).toBeVisible();
    await bell.click();
    await expect(dialog).toContainText("Browser notifications are on");
    const taskLink = dialog.getByRole("link", { name: task.title });
    const eventLink = dialog.getByRole("link", { name: event.title });
    await expect(taskLink).toHaveAttribute("href", "#/calendar/task/view/demo/supplies");
    await expect(eventLink).toHaveAttribute("href", "#/calendar/view/studio");
    await page.evaluate(() => document.fonts.ready);
    expect(await dialog.evaluate((el) => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1);
    expect(state.writes).toEqual([]);
    await page.screenshot({
      path: info.outputPath(mobile ? "notifications-mobile.png" : "notifications.png"),
    });
    await (mobile ? eventLink : taskLink).click();
    await expect(dialog).toHaveCount(0);
    await expect(page).toHaveURL(
      mobile ? /#\/calendar\/view\/studio$/ : /#\/calendar\/task\/view\/demo\/supplies$/,
    );
    await expect(
      page.getByRole("heading", { level: 2, name: mobile ? event.title : task.title }),
    ).toBeVisible();
    await expect(bell.locator('[aria-label="1 unread notification"]')).toBeVisible();
    expect(state.writes).toEqual([[mobile ? event.id : task.id]]);
  });
}

test("the bell polls while closed and marking all read leaves later arrivals unread", async ({
  page,
}) => {
  await page.clock.install({ time: new Date("2026-12-17T20:00:00Z") });
  const { state, bell, dialog, shown } = await notifications(page, [task]);
  await page.goto("/");
  const oneUnread = bell.locator('[aria-label="1 unread notification"]');
  await expect(oneUnread).toBeVisible();
  const announcements = page.getByText(/created from email\.$/);
  await expect(announcements).toHaveCount(0);
  expect(await shown()).toEqual([]);
  state.notices.unshift(event);
  await page.clock.fastForward(16_000);
  await expect(bell.locator('[aria-label="2 unread notifications"]')).toBeVisible();
  await expect(announcements).toHaveText(["Event created from email."]);
  await expect.poll(shown).toHaveLength(1);
  await page.evaluate(() => window.browserNotices.click());
  await expect(dialog).toContainText("Browser notifications are on");
  expect(await page.evaluate(() => window.browserNotices.focused)).toBe(true);
  const markAll = dialog.getByRole("button", { name: "Mark all as read" });
  await expect(markAll).toBeVisible();
  const refreshed = page.waitForResponse("**/api/messages/notifications");
  await dialog.getByRole("button", { name: "Refresh notifications" }).click();
  await refreshed;
  await expect(announcements).toHaveCount(1);
  expect(await shown()).toHaveLength(1);
  const later = {
    ...task,
    id: "79cff953-f92e-486f-97f8-2868a6429ad9",
    title: "Return the easels",
    itemId: "easels",
    createdUtc: "2026-12-17T20:00:17Z",
  };
  state.notices.unshift(later);
  await markAll.click();
  await expect.poll(() => state.writes).toEqual([[event.id, task.id]]);
  await page.keyboard.press("Escape");
  await page.clock.fastForward(16_000);
  await expect(oneUnread).toBeVisible();
  await bell.click();
  await expect(dialog.getByRole("button", { name: /^Mark as read/ })).toHaveCount(1);
  await expect(dialog.getByRole("button", { name: "Mark as read · " + later.title })).toBeVisible();
  await expect.poll(shown).toHaveLength(2);
  const issued = await shown();
  expect(issued).toEqual(
    ["Event", "Task"].map((kind) => ({
      title: "DayByDay",
      options: { body: kind + " created from email.", tag: expect.stringMatching(/\S/) },
    })),
  );
  expect(issued[0].options.tag).not.toEqual(issued[1].options.tag);
  for (const item of [event, task, later]) {
    expect(JSON.stringify(issued)).not.toContain(item.title);
    expect(JSON.stringify(issued)).not.toContain(item.itemId);
  }
});

test("only user actions prompt for permission and a dismissed request can be retried", async ({
  page,
}) => {
  const { bell, dialog, prompts, shown } = await notifications(page, [task], "default", [
    "default",
    "granted",
  ]);
  await page.goto("/");
  await expect(bell.locator('[aria-label="1 unread notification"]')).toBeVisible();
  expect(await prompts()).toBe(0);
  await bell.click();
  await expect.poll(prompts).toBe(1);
  await dialog.getByRole("button", { name: "Enable browser notifications" }).click();
  await expect(dialog).toContainText("Browser notifications are on");
  expect(await prompts()).toBe(2);
  expect(await shown()).toEqual([]);
});

test("denying browser notifications keeps the inbox available without repeated prompts", async ({
  page,
}) => {
  const { bell, dialog, prompts } = await notifications(page, [task], "default", ["denied"]);
  await page.goto("/");
  await bell.click();
  await expect(dialog).toContainText("Browser notifications are blocked");
  await page.keyboard.press("Escape");
  await bell.click();
  await expect(dialog).toContainText("Browser notifications are blocked");
  await expect(dialog.getByRole("link", { name: task.title })).toBeVisible();
  expect(await prompts()).toBe(1);
  await expect(page.getByRole("button", { name: "Enable alerts" })).toHaveCount(0);
});

test("the sign-in invitation enables alerts while the tab is in the background", async ({
  page,
}) => {
  await page.clock.install();
  await page.setViewportSize({ width: 360, height: 800 });
  const { state, bell, shown, prompts } = await notifications(page, [event], "default", [
    "granted",
  ]);
  await page.goto("/");
  await expect(bell.locator('[aria-label="1 unread notification"]')).toBeVisible();
  const enable = page.getByRole("button", { name: "Enable alerts" });
  await expect(enable).toBeVisible();
  await expect(page.locator("[data-sonner-toast]")).toBeInViewport({ ratio: 1 });
  expect(await prompts()).toBe(0);
  await enable.click();
  await expect.poll(prompts).toBe(1);
  await expect(enable).toHaveCount(0);
  expect(await shown()).toEqual([]);
  await page.evaluate(() => {
    Object.defineProperty(document, "visibilityState", { value: "hidden" });
    document.dispatchEvent(new Event("visibilitychange"));
  });
  state.notices.unshift(task);
  await page.clock.fastForward(16_000);
  await expect.poll(shown).toHaveLength(1);
  await expect(bell.locator('[aria-label="2 unread notifications"]')).toBeVisible();
});

test("revoking permission suppresses the next browser alert while the badge updates", async ({
  page,
}) => {
  await page.clock.install();
  const { state, bell, dialog, prompts, shown } = await notifications(page, [task]);
  await page.goto("/");
  await expect(bell.locator('[aria-label="1 unread notification"]')).toBeVisible();
  await page.evaluate(() => {
    window.browserNotices.permission = "denied";
  });
  state.notices.unshift(event);
  await page.clock.fastForward(16_000);
  await expect(bell.locator('[aria-label="2 unread notifications"]')).toBeVisible();
  await bell.click();
  await expect(dialog).toContainText("Browser notifications are blocked");
  expect(await prompts()).toBe(0);
  expect(await shown()).toEqual([]);
});

test("notifications retry failed loads and acknowledgements without rendering HTML", async ({
  page,
}) => {
  const title = "<img src=x> Check the proofs";
  const { state, bell, dialog } = await notifications(
    page,
    [{ ...task, title }, event],
    "unsupported",
  );
  state.failLoad = true;
  await page.goto("/");
  await bell.click();
  const retry = dialog.getByRole("button", { name: "Retry" });
  await expect(retry).toBeVisible();
  await expect(dialog.getByRole("button", { name: "Enable browser notifications" })).toHaveCount(0);
  state.failLoad = false;
  await retry.click();
  await expect(dialog.getByRole("link", { name: title })).toBeVisible();
  await expect(dialog.locator("img")).toHaveCount(0);
  state.failRead = true;
  const mark = dialog.getByRole("button", { name: "Mark as read · " + title });
  await mark.click();
  await expect(dialog.getByRole("alert")).toBeVisible();
  await expect(mark).toBeEnabled();
  state.failRead = false;
  await mark.click();
  await expect(mark).toHaveCount(0);
  await expect(dialog.getByRole("alert")).toHaveCount(0);
  expect(state.writes).toEqual([[task.id], [task.id]]);
  await page.reload();
  await expect(bell.locator('[aria-label="1 unread notification"]')).toBeVisible();
  await expect(dialog).toBeVisible();
  await expect(dialog.getByRole("link", { name: title })).toBeVisible();
  await expect(dialog.getByRole("button", { name: "Mark as read · " + event.title })).toBeVisible();
  await expect(mark).toHaveCount(0);
});

test("mobile delivery uses the installed worker without exposing the record", async ({ page }) => {
  await page.clock.install();
  const { state, bell, shown, dialog } = await notifications(page, [event], "mobile");
  await page.goto("/");
  await expect(bell.locator('[aria-label="1 unread notification"]')).toBeVisible();
  state.notices.unshift(task);
  await page.clock.fastForward(16_000);
  await expect.poll(shown).toEqual([
    {
      title: "DayByDay",
      options: { body: "Task created from email.", tag: "daybyday-" + task.id },
    },
  ]);
  const worker = await page.evaluate(
    async () => (await navigator.serviceWorker.ready).active?.scriptURL,
  );
  expect(worker).toMatch(/\/notification-worker\.js$/);
  await page.evaluate(() =>
    navigator.serviceWorker.dispatchEvent(
      new MessageEvent("message", { data: "daybyday:open-notifications" }),
    ),
  );
  await expect(dialog.getByRole("link", { name: task.title })).toBeVisible();
  expect(state.writes).toEqual([]);
});

test("selecting a browser notification preserves an open creation draft", async ({ page }) => {
  await page.clock.install();
  const { state, bell, shown, dialog } = await notifications(page, [task]);
  await page.goto("/");
  await expect(bell.locator('[aria-label="1 unread notification"]')).toBeVisible();
  await page.getByRole("button", { name: "New task", exact: true }).click();
  const field = page.getByRole("dialog").getByLabel("Title", { exact: true });
  await field.fill("Unfinished draft");
  state.notices.unshift(event);
  await page.clock.fastForward(16_000);
  await expect.poll(shown).toHaveLength(1);
  await page.evaluate(() => window.browserNotices.click());
  await expect(dialog).toHaveCount(0);
  await expect(field).toHaveValue("Unfinished draft");
});

test("a decision opens the SMS conversation without exposing content in an alert", async ({
  page,
}) => {
  await page.clock.install();
  const { state, bell, dialog, shown } = await notifications(page, [task]);
  await page.goto("/");
  await expect(bell.locator('[aria-label="1 unread notification"]')).toBeVisible();
  const notice = {
    ...event,
    channel: "sms",
    kind: "decision",
    itemKind: null,
    itemId: null,
    threadId: "sample-thread",
  };
  state.notices.unshift(notice);
  await page.clock.fastForward(16_000);
  await expect.poll(shown).toEqual([
    {
      title: "DayByDay",
      options: { body: "A text message needs your review.", tag: "daybyday-" + notice.id },
    },
  ]);
  await bell.click();
  await expect(dialog.getByRole("link", { name: notice.title })).toHaveAttribute(
    "href",
    "#/messages/view/sample-thread",
  );
  await expect(dialog).toContainText("Review · SMS");
});
