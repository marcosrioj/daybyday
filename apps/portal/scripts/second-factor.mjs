import { chromium, expect } from "@playwright/test";
import path from "node:path";

const root = process.argv[2];
if (!/^\/tmp\/day test\.[a-zA-Z0-9]{8}$/.test(root))
  throw Error("Expected native test fixture");
const url = "https://localhost:7443";
const browser = await chromium.launch({
  env: {
    ...process.env,
    HOME: root,
    XDG_CONFIG_HOME: path.join(root, ".config"),
    XDG_DATA_HOME: path.join(root, ".local/share"),
  },
});
try {
  const context = await browser.newContext({
    locale: "pt-BR",
    viewport: { width: 1440, height: 900 },
  });
  const page = await context.newPage();
  page.setDefaultTimeout(15000);
  const protocol = await context.newCDPSession(page);
  await protocol.send("WebAuthn.enable");
  const { authenticatorId } = await protocol.send(
    "WebAuthn.addVirtualAuthenticator",
    {
      options: {
        protocol: "ctap2",
        ctap2Version: "ctap2_1",
        transport: "internal",
        hasResidentKey: true,
        hasUserVerification: true,
        isUserVerified: true,
        automaticPresenceSimulation: true,
      },
    },
  );
  const phrase = "DBD-SYNTHETIC 12 Zebra ! temporary";
  const unlock = async (factor) => {
    await page.getByLabel("Frase secreta", { exact: true }).fill(phrase);
    const submitted = page.waitForRequest(
      (r) => r.url() === url + "/api/session/unlock",
    );
    await page.getByRole("button", { name: "Abrir cofre" }).click();
    const body = (await submitted).postDataJSON();
    expect(Boolean(body.assertion)).toBe(factor);
    await expect(page.getByLabel("Nova tarefa", { exact: true })).toBeVisible();
  };
  const configure = async (enabled) => {
    await page
      .getByRole("navigation")
      .getByRole("button", { name: "Configurações" })
      .click();
    await page.getByRole("button", { name: "Segurança", exact: true }).click();
    await page
      .getByLabel("Confirmar frase secreta", { exact: true })
      .fill(phrase);
    const acknowledged = page.waitForResponse(
      (r) => r.url() === url + "/api/webauthn/configure",
    );
    await page
      .getByRole("button", {
        name: enabled ? "Ativar segundo fator" : "Desativar segundo fator",
        exact: true,
      })
      .click();
    expect((await acknowledged).status()).toBe(200);
    await expect(
      page.getByRole("button", { name: "Abrir cofre" }),
    ).toBeVisible();
  };
  await page.goto(url);
  await unlock(false);
  await configure(true);
  expect(
    (await protocol.send("WebAuthn.getCredentials", { authenticatorId }))
      .credentials,
  ).toHaveLength(1);
  const refused = await page.evaluate(async (passphrase) => {
    const { csrf } = await (await fetch("/api/session")).json();
    return (
      await fetch("/api/session/unlock", {
        method: "POST",
        headers: { "Content-Type": "application/json", "X-CSRF": csrf },
        body: JSON.stringify({ passphrase }),
      })
    ).status;
  }, phrase);
  expect(refused).toBe(401);
  // Respect the server delay after the intentional wrong-authentication attempt.
  await new Promise((resolve) => setTimeout(resolve, 1500));
  await unlock(true);
  await configure(false);
  await unlock(false);
  const locked = page.waitForResponse(
    (r) => r.url() === url + "/api/session/lock",
  );
  await page.getByRole("button", { name: "Bloquear", exact: true }).click();
  expect((await locked).status()).toBe(200);
  console.log(
    "Chromium HTTPS WebAuthn, user verification, missing assertion rejection and revocation OK",
  );
} finally {
  await browser.close();
}
