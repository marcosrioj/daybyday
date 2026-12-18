import { firefox, expect } from "@playwright/test";
import path from "node:path";
const root = process.argv[2];
const url = "https://localhost:7443";
if (!/^\/tmp\/day test\.[a-zA-Z0-9]{8}$/.test(root))
  throw Error("Expected native test fixture");
const launch = (profile) =>
  firefox.launchPersistentContext(path.join(root, profile), {
    headless: true,
    locale: "pt-BR",
    viewport: { width: 1440, height: 900 },
  });
const owner = await launch("owner");
try {
  const page = await owner.newPage();
  page.setDefaultTimeout(10000);
  page.on("pageerror", (err) => console.log("Browser exception", err.name));
  page.on("response", (res) => {
    if (!res.ok()) console.log(new URL(res.url()).pathname, res.status());
  });
  await page.goto(url);
  await page
    .getByLabel("Frase secreta")
    .fill("DBD-SYNTHETIC 12 Zebra ! temporary");
  await page.getByRole("button", { name: "Abrir cofre" }).click();
  await expect(
    page.getByText("DBD-SYNTHETIC <script>bad()</script>", { exact: true }),
  ).toBeVisible();
  const title = "DBD-SYNTHETIC Firefox";
  await page.getByLabel("Nova tarefa", { exact: true }).fill(title);
  await page.getByLabel("Nova tarefa", { exact: true }).press("Enter");
  await expect(page.getByText(title, { exact: true })).toBeVisible();
  await page
    .getByRole("navigation")
    .getByRole("button", { name: "Rotinas", exact: true })
    .click();
  const dispatched = page.waitForResponse(
    (r) => r.request().method() === "POST" && r.url().endsWith("/run"),
  );
  await page
    .getByRole("button", { name: "Simular", exact: true })
    .first()
    .click();
  const receipt = await dispatched;
  expect(receipt.status()).toBe(202);
  const correlation = await receipt.json();
  const run = page.locator("section").filter({ hasText: correlation });
  await expect(run.getByText("Concluída", { exact: true })).toBeVisible({
    timeout: 20000,
  });
  await expect(run.getByText(/Simulação/)).toBeVisible();
  await page
    .getByRole("navigation")
    .getByRole("button", { name: "Hoje", exact: true })
    .click();
  await expect(page.getByText(title, { exact: true })).toBeVisible();
  const outsider = await launch("outsider");
  try {
    const other = await outsider.newPage();
    await other.goto(url);
    await expect(other.getByLabel("Frase secreta")).toBeVisible();
    await expect(other.getByText(title)).toHaveCount(0);
    expect(
      await other.evaluate(
        async () => (await fetch("/api/planning/tasks")).status,
      ),
    ).toBe(401);
  } finally {
    await outsider.close();
  }
  const second = await owner.newPage();
  await second.goto(url);
  await expect(second.getByText(title, { exact: true })).toBeVisible();
  const locked = second.waitForResponse(
    (r) => r.url() === url + "/api/session/lock",
  );
  await second.getByRole("button", { name: "Bloquear", exact: true }).click();
  expect((await locked).status()).toBe(200);
  for (const tab of [page, second]) {
    await expect(tab.getByText(title)).toHaveCount(0);
    await expect(tab.getByLabel("Frase secreta")).toBeVisible();
  }
  console.log(
    "Firefox HTTPS, capture, simulation, session isolation and two-tab lock OK",
  );
} finally {
  await owner.close();
}
