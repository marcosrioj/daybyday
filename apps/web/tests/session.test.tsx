import { afterEach, expect, it, vi } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { SessionProvider, useSession } from "../src/providers/session";

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

it("clears private queries and cancels the previous client when session status expires", async () => {
  const queries = new QueryClient();
  const status = {
    authenticated: false,
    providers: [{ id: "google", name: "Google" }],
    csrf: "new-csrf",
  };
  vi.stubGlobal(
    "fetch",
    vi
      .fn()
      .mockResolvedValueOnce(
        Response.json({
          ...status,
          authenticated: true,
          csrf: "old-csrf",
          expiresUtc: "2099-01-01T00:00:00Z",
        }),
      )
      .mockResolvedValueOnce(Response.json(status)),
  );
  const rendered = vi.fn();
  function PrivatePage() {
    const { api } = useSession();
    rendered(api);
    return <p>Private workspace</p>;
  }
  render(
    <QueryClientProvider client={queries}>
      <SessionProvider entry={<p>Sign in</p>}>
        <PrivatePage />
      </SessionProvider>
    </QueryClientProvider>,
  );
  expect(rendered).not.toHaveBeenCalled();
  await screen.findByText("Private workspace");
  queries.setQueryData(["questions", "sample"], "private sentinel");
  const privateClient = rendered.mock.calls[0][0];
  expect(privateClient.disposed()).toBe(false);
  await queries.invalidateQueries({ queryKey: ["session"] });
  await screen.findByText("Sign in");
  expect(screen.queryByText("Private workspace")).toBeNull();
  expect(queries.getQueryData(["questions", "sample"])).toBeUndefined();
  expect(privateClient.disposed()).toBe(true);
  expect(queries.getQueryData(["session"])).toEqual(status);
});
