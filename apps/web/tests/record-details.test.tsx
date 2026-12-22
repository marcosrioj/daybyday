import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, expect, it, vi } from "vitest";
import { newEvent } from "../src/domains/planning/calendar";
import { createItem } from "../src/domains/planning/items";
import RecordDetails from "../src/domains/planning/record-details";
import { recordRoute } from "../src/domains/planning/record-route";
import { PreferencesProvider } from "../src/providers/preferences";
import { SessionProvider } from "../src/providers/session";

afterEach(() => {
  cleanup();
  history.replaceState(null, "", "/");
  vi.unstubAllGlobals();
});

it("opens a bookmarked editor when the task query resolves before the workspace rerenders", () => {
  const path = ["task", "view", "demo", "weekend", "edit"];
  history.replaceState(null, "", "/#/calendar/" + path.join("/"));
  const client = new QueryClient({ defaultOptions: { queries: { staleTime: Infinity } } });
  client.setQueryData(["session"], { authenticated: true, providers: [], csrf: "demo" });
  const list = { id: "demo", title: "Demo" };
  const task = { ...createItem(list, null, "Plan the weekend"), id: "weekend", etag: "v2" };
  client.setQueryData(["tasks"], { lists: [list], tasks: [task] });
  vi.stubGlobal(
    "fetch",
    vi.fn(async () => Response.json({ events: [] })),
  );
  const workspace = { today: "2026-12-21", items: [], lists: [], connect: vi.fn(), open: vi.fn() };
  render(
    <QueryClientProvider client={client}>
      <SessionProvider entry={null}>
        <PreferencesProvider>
          <RecordDetails {...workspace} route={recordRoute("calendar", path)!} />
        </PreferencesProvider>
      </SessionProvider>
    </QueryClientProvider>,
  );
  const title = screen.getByLabelText("Title", { exact: true }) as HTMLInputElement;
  expect(title.value).toBe(task.title);
  expect(title.readOnly).toBe(false);
});

it("leads to a meeting on any service and names its site", () => {
  const event = {
    ...newEvent("2026-12-22", "Interview"),
    id: "interview",
    etag: "v1",
    meetingLink: "https://us02web.zoom.us/j/5551234567?pwd=sample",
  };
  const path = ["view", event.id];
  history.replaceState(null, "", "/#/calendar/" + path.join("/"));
  const client = new QueryClient({ defaultOptions: { queries: { staleTime: Infinity } } });
  client.setQueryData(["session"], { authenticated: true, providers: [], csrf: "demo" });
  client.setQueryData(["event", event.id], event);
  vi.stubGlobal(
    "fetch",
    vi.fn(async () => Response.json({ items: [], total: 0 })),
  );
  const workspace = { today: "2026-12-22", items: [], lists: [], connect: vi.fn(), open: vi.fn() };
  render(
    <QueryClientProvider client={client}>
      <SessionProvider entry={null}>
        <PreferencesProvider>
          <RecordDetails {...workspace} route={recordRoute("calendar", path)!} />
        </PreferencesProvider>
      </SessionProvider>
    </QueryClientProvider>,
  );
  const link = screen.getByRole("link", { name: /Join the meeting · us02web\.zoom\.us/ });
  expect(link.getAttribute("href")).toBe(event.meetingLink);
});
