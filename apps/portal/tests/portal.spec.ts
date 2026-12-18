import { test, expect, type BrowserContext } from "@playwright/test";
import type { Item } from "../src/shared/types/contracts";

const sentinel = "Preparar revisão <script>oops()</script>";
const backupId = "59666225-0a32-41ad-abc0-f02cf9ab1a79";
async function fixtures(context: BrowserContext) {
  let unlocked = false;
  const items: Item[] = [];
  const csrf = "unit-test";
  await context.route("**/api/**", async (route) => {
    const req = route.request(),
      path = new URL(req.url()).pathname;
    const ok = (json: unknown) => route.fulfill({ json });
    if (req.method() !== "GET" && req.headers()["x-csrf"] !== csrf)
      return route.fulfill({ status: 403 });
    if (path === "/api/webauthn/options")
      return ok({ required: false, options: null });
    if (path === "/api/session")
      return ok({ unlocked, initialized: true, csrf, idleMinutes: 5 });
    if (path === "/api/session/unlock") {
      unlocked = true;
      return ok(true);
    }
    if (!unlocked) return route.fulfill({ status: 401 });
    if (path === "/api/session/lock") {
      unlocked = false;
      return ok(true);
    }
    if (path === "/api/session/activity") return ok(true);
    if (path.startsWith("/api/planning/tasks")) {
      if (req.method() === "GET") return ok(items);
      const body = req.postDataJSON() as Item;
      if (!body.version) items.push({ ...body, version: 1 });
      else
        items.splice(
          items.findIndex((i) => i.id === body.id),
          1,
          { ...body, version: body.version + 1 },
        );
      return ok(body.id);
    }
    if (path === "/api/operations/backups")
      return ok({
        path: "/tmp/day-by-day-test/backups",
        hours: 6,
        items: [
          {
            id: backupId,
            requestedUtc: "2026-12-17T08:00:00Z",
            completedUtc: "2026-12-17T08:01:00Z",
            sizeBytes: 100000,
            status: "completed",
          },
        ],
      });
    if (path === "/api/automation/routines")
      return ok([
        {
          id: "routine-test",
          name: "Planejar meu dia",
          kind: "plan",
          zone: "America/Vancouver",
          cron: "0 8 * * *",
          paused: true,
          version: 1,
          nextUtc: [],
        },
      ]);
    return ok([]);
  });
  return () => {
    unlocked = false;
  };
}
for (const width of [360, 768, 1440]) {
  test("vault and workspace " + width, async ({ context, page }, info) => {
    const errors: string[] = [];
    page.on("pageerror", (error) => errors.push(error.name));
    await fixtures(context);
    await page.setViewportSize({ width, height: 900 });
    await page.emulateMedia({
      colorScheme: width === 768 ? "dark" : "light",
      reducedMotion: "reduce",
    });
    const shot = async (name: string) => {
      await page.evaluate(() => document.fonts.ready);
      expect(
        await page.evaluate(() => document.documentElement.scrollWidth),
      ).toBeLessThanOrEqual(width);
      await page.screenshot({
        path: info.outputPath(name + ".png"),
        fullPage: true,
      });
    };
    await page.goto("/");
    await expect(page.getByLabel("Frase secreta")).toBeVisible();
    await shot("locked");
    await page
      .getByLabel("Frase secreta")
      .fill("DBD-SYNTHETIC fixture passphrase !");
    await page.keyboard.press("Enter");
    const input = page.getByLabel("Nova tarefa", { exact: true });
    await input.fill(sentinel);
    await input.press("Enter");
    const title = page.getByText(sentinel, { exact: true });
    await expect(title).toBeVisible();
    await shot("today");
    await page.locator(".title").focus();
    await page.keyboard.press("Enter");
    await expect(page.getByRole("dialog")).toBeVisible();
    await shot("editor");
    await page.keyboard.press("Escape");
    await expect(page.getByRole("dialog")).toHaveCount(0);
    await expect(page.locator(".title")).toBeFocused();
    await page.keyboard.press("Control+k");
    await expect(page.getByRole("dialog").getByRole("textbox")).toBeFocused();
    await page.keyboard.press("Escape");
    expect(
      await page.evaluate(
        () => JSON.stringify(localStorage) + JSON.stringify(sessionStorage),
      ),
    ).not.toContain("Preparar");
    async function go(name: string) {
      if (width < 1280)
        await page.getByRole("button", { name: "Menu", exact: true }).click();
      await page
        .getByRole("navigation")
        .getByRole("button", { name, exact: true })
        .click();
    }
    await go("Agenda");
    await shot("calendar");
    await go("Rotinas");
    await expect(page.getByText("Planejar meu dia")).toBeVisible();
    await shot("routine");
    await go("Configurações");
    await page.getByRole("button", { name: "Backups" }).click();
    await expect(page.getByText("Backup local")).toBeVisible();
    await shot("backup");
    await page.getByRole("button", { name: "Ensaiar recuperação" }).click();
    await expect(page.getByRole("dialog")).toContainText(
      `./daybyday restore --dry-run ${backupId} --kit "$HOME/DayByDay/kit"`,
    );
    await page.keyboard.press("Escape");
    await go("Hoje");
    const second = await context.newPage();
    await second.goto("/");
    await expect(second.getByText(sentinel, { exact: true })).toBeVisible();
    await second.getByRole("button", { name: "Bloquear", exact: true }).click();
    await expect(page.getByLabel("Frase secreta")).toBeVisible();
    await expect(title).toHaveCount(0);
    expect(errors).toEqual([]);
  });
}

test("background pages re-check session and discard forms after expiry", async ({
  context,
  page,
}) => {
  const expire = await fixtures(context);
  await page.goto("/");
  await page.getByLabel("Frase secreta").fill("DBD-SYNTHETIC temporary value");
  await page.keyboard.press("Enter");
  const input = page.getByRole("textbox", { name: "Nova tarefa", exact: true });
  await input.fill("DBD-SYNTHETIC draft");
  const tab = await context.newPage();
  await tab.goto("/");
  await expect(
    tab.getByRole("textbox", { name: "Nova tarefa", exact: true }),
  ).toBeVisible();
  expire();
  await Promise.all(
    [tab, page].map((p) =>
      p.evaluate(() =>
        window.dispatchEvent(
          new PageTransitionEvent("pageshow", { persisted: true }),
        ),
      ),
    ),
  );
  for (const p of [tab, page]) {
    await expect(p.getByLabel("Frase secreta")).toBeVisible();
    await expect(p.locator("#capture")).toHaveCount(0);
    expect(await p.content()).not.toContain("DBD-SYNTHETIC");
  }
});
test("task completion, undo, details and private local search", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await page.goto("/");
  await page.getByLabel("Frase secreta").fill("DBD-SYNTHETIC temporary value");
  await page.keyboard.press("Enter");
  const input = page.getByRole("textbox", { name: "Nova tarefa", exact: true });
  await input.fill("Compromisso");
  await input.press("Enter");
  await page.getByRole("button", { name: /Concluir ou reabrir/ }).click();
  await expect(page.getByText("Compromisso", { exact: true })).toHaveCount(0);
  await page.getByRole("button", { name: "Desfazer", exact: true }).click();
  await page.getByText("Compromisso", { exact: true }).click();
  await page.getByLabel("Conteúdo").fill("DBD-SYNTHETIC registro");
  await page.getByRole("button", { name: "Salvar", exact: true }).click();
  await expect(page.getByRole("dialog")).toHaveCount(0);
  await page.keyboard.press("Control+k");
  await page.getByRole("dialog").getByRole("textbox").fill("registro");
  await expect(
    page.getByRole("dialog").getByText("Compromisso", { exact: true }),
  ).toBeVisible();
  expect(page.url()).not.toContain("registro");
});
test("session lock wins over an in-flight mutation", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await page.goto("/");
  await page.getByLabel("Frase secreta").fill("DBD-SYNTHETIC temporary value");
  await page.keyboard.press("Enter");
  let done: () => void = () => {};
  const hold = new Promise<void>((resolve) => {
    done = resolve;
  });
  await page.route("**/api/planning/tasks", async (route) => {
    await hold;
    await route.fulfill({ json: "mock" });
  });
  const input = page.getByRole("textbox", { name: "Nova tarefa", exact: true });
  await input.fill("DBD-SYNTHETIC");
  const started = page.waitForRequest(
    (r) => r.url().endsWith("/api/planning/tasks") && r.method() === "POST",
  );
  await input.press("Enter");
  await started;
  await page.getByRole("button", { name: "Bloquear", exact: true }).click();
  done();
  await expect(page.getByLabel("Frase secreta")).toBeVisible();
  expect(await page.content()).not.toContain("DBD-SYNTHETIC");
  await expect(page.getByText("Salvo")).toHaveCount(0);
});

test("synthetic day with conflicts and 200% text size", async ({
  context,
  page,
}, info) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date("2026-12-17T16:00:00Z"));
  await page.setViewportSize({ width: 1440, height: 900 });
  const common = {
    version: 1,
    description: "",
    listName: "",
    tags: "",
    priority: 0,
    dueDate: "2026-12-17",
    startUtc: null,
    endUtc: null,
    kind: "task",
    recurrence: "none",
    completed: false,
    archived: false,
  };
  const data = [
    {
      id: "a",
      title: "Escolher livros para o clube",
      listName: "Leitura",
      dueDate: "2026-12-16",
    },
    {
      id: "b",
      title: "Preparar a pauta da oficina",
      listName: "Oficina",
      priority: 3,
    },
    { id: "c", title: "Separar materiais de desenho", listName: "Oficina" },
    {
      id: "d",
      title: "Devolver livros na biblioteca",
      listName: "Leitura",
      startUtc: "2026-12-17T23:00:00Z",
    },
    {
      id: "e",
      title: "Planejamento da oficina",
      kind: "event",
      startUtc: "2026-12-17T18:00:00Z",
      endUtc: "2026-12-17T19:00:00Z",
    },
    {
      id: "f",
      title: "Revisão da pauta",
      kind: "event",
      startUtc: "2026-12-17T18:30:00Z",
      endUtc: "2026-12-17T19:00:00Z",
    },
  ].map((row) => ({ ...common, ...row }));
  await page.route("**/api/planning/tasks?*", (route) =>
    route.fulfill({ json: data }),
  );
  await page.goto("/");
  await page.getByLabel("Frase secreta").fill("DBD-SYNTHETIC temporary value");
  await page.keyboard.press("Enter");
  await expect(page.getByText("Conflito", { exact: true })).toHaveCount(2);
  await page.evaluate(() => document.fonts.ready);
  await page.screenshot({
    path: info.outputPath("agenda.png"),
    fullPage: true,
  });
  await page.setViewportSize({ width: 720, height: 450 });
  await page.evaluate(() => {
    document.documentElement.style.fontSize = "200%";
  });
  expect(
    await page.evaluate(() => document.documentElement.scrollWidth),
  ).toBeLessThanOrEqual(720);
  await page.screenshot({
    path: info.outputPath("large-text.png"),
    fullPage: true,
  });
});
