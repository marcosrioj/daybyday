import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, expect, it, vi } from "vitest";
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
  client.setQueryData(["session"], { authenticated: true, connected: true, csrf: "demo" });
  const list = { id: "demo", title: "Demo" };
  const task = { ...createItem(list, null, "Plan the weekend"), id: "weekend", etag: "v2" };
  client.setQueryData(["google-tasks"], { connected: true, lists: [list], tasks: [task] });
  vi.stubGlobal(
    "fetch",
    vi.fn(async () => Response.json({ connected: true, events: [] })),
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
