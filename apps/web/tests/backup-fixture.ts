import { expect, type BrowserContext } from "@playwright/test";
import type { Backup } from "../src/shared/types/contracts";

export const sampleArchive = Buffer.from(JSON.stringify({ format: "daybyday", fixture: true }));
export const sampleFileName = "daybyday-20261217-230000-12345678.daybyday.json";

// A member is held to a limit. When the list is full, restoring deletes the oldest other backup, as the host does.
export async function backupFixture(
  context: BrowserContext,
  count = 0,
  rejectUpload = false,
  member?: { limit: number },
) {
  const backups: Backup[] = [];
  const actions: string[] = [];
  const add = (source: string, createdUtc: string, savedUtc = createdUtc) => {
    const id = crypto.randomUUID();
    backups.unshift({
      id,
      source,
      createdUtc,
      savedUtc,
      sizeBytes: 65536,
      questions: 18,
      tags: 9,
      activity: 72,
      hasSettings: source !== "upload",
    });
    return id;
  };
  for (let index = 0; index < count; index++) {
    const created = new Date(Date.UTC(2026, 11, 14, 23 + 24 * index)).toISOString();
    if (index === 1) add("upload", "2026-12-12T18:30:00Z", created);
    else add(index === 2 ? "safety" : "manual", created);
  }
  await context.route("**/api/backups**", async (route) => {
    const request = route.request();
    const { pathname, searchParams } = new URL(request.url());
    if (request.method() === "GET" && pathname === "/api/backups") {
      const offset = Number(searchParams.get("offset"));
      const end = offset + Number(searchParams.get("limit"));
      return route.fulfill({
        json: {
          items: backups.slice(offset, end),
          hasMore: end < backups.length,
          total: backups.length,
          limit: member?.limit ?? 100,
          replacesOldest: !!member,
        },
      });
    }
    if (request.method() === "GET" && pathname === "/api/backups/" + backups[0].id + "/download")
      return route.fulfill({
        contentType: "application/octet-stream",
        headers: { "Content-Disposition": "attachment; filename=" + sampleFileName },
        body: sampleArchive,
      });

    expect(request.method()).toBe("POST");
    expect(request.headers()["x-csrf"]).toBe("unit-test");
    actions.push(pathname);
    if (pathname === "/api/backups") {
      expect(request.postData()).toBeNull();
      return route.fulfill({ status: 201, json: add("manual", "2026-12-17T23:00:00Z") });
    }
    if (pathname === "/api/backups/upload") {
      expect(request.headers()["content-type"]).toBe("application/octet-stream");
      // WebKit exposes the upload headers but omits file bodies from route interception.
      if (context.browser()?.browserType().name() !== "webkit")
        expect(request.postDataBuffer()).toEqual(rejectUpload ? Buffer.from("{}") : sampleArchive);
      if (rejectUpload)
        return route.fulfill({
          status: 422,
          json: { errorCode: "invalid_backup", detail: "private diagnostic" },
        });
      return route.fulfill({
        status: 201,
        json: add("upload", "2026-12-12T18:30:00Z", "2026-12-18T00:00:00Z"),
      });
    }
    expect(pathname).toMatch(/^\/api\/backups\/[0-9a-f-]{36}\/restore$/);
    expect(request.postDataJSON()).toEqual({ confirmation: "RESTORE" });
    const restoring = pathname.split("/")[3];
    // The server answers with the safety copy's ID alone. A member at the limit loses the oldest other backup, which
    // the page finds out by reading the list again.
    if (member && backups.length >= member.limit) {
      const oldest = backups.findLast((copy) => copy.id !== restoring)!;
      backups.splice(backups.indexOf(oldest), 1);
    }
    return route.fulfill({ json: add("safety", "2026-12-18T02:30:00Z") });
  });
  return { actions, backups };
}
