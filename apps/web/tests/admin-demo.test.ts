import { expect, it } from "vitest";
import { createDemo } from "../dev/demo";
import type { Schema } from "../src/shared/types/contracts";

function preview() {
  const demo = createDemo("2026-12-18", { messages: true, email: true });
  return async (path: string, method = "GET", body?: object, status = 200) => {
    const response = await demo(
      new Request("https://day.example.invalid/api/" + path, {
        method,
        body: JSON.stringify(body),
      }),
    );
    expect(response.status, path).toBe(status);
    return response.json();
  };
}

it("keeps account changes and storage cleanup in the current admin preview", async () => {
  const send = preview();
  const before = await send("admin/overview");
  const { items }: Schema["UserPageDto"] = await send("users");
  expect(before.users).toBe(items.length);
  const admin = items.find((user) => user.role === "admin")!;
  await send("users/" + admin.id, "DELETE", undefined, 409);
  const person = items.find((user) => user.role === "user" && !user.disabledUtc)!;
  await send("users/" + person.id + "/disabled?value=true", "POST");
  expect((await send("admin/overview")).disabledUsers).toBe(before.disabledUsers + 1);
  await send("users/" + person.id, "DELETE");
  expect((await send("admin/overview")).users).toBe(items.length - 1);

  const { areas }: Schema["StorageDto"] = await send("admin/storage");
  const area = areas.find((row) => Number(row.unreferenced) > 0)!;
  await send("admin/storage/" + area.name + "/sweep", "POST");
  expect((await send("admin/storage")).areas).toContainEqual(
    expect.objectContaining({ name: area.name, unreferenced: 0 }),
  );
  const reloaded = preview();
  expect(await reloaded("admin/overview")).toEqual(before);
});

it("closes the admin preview for a user who gives up the role", async () => {
  const send = preview();
  const { items }: Schema["UserPageDto"] = await send("users");
  const admin = items.find((user) => user.role === "admin")!;
  const next = items.find((user) => user.role === "user" && !user.disabledUtc)!;
  await send("users/" + next.id + "/role", "PUT", { role: "admin" });
  await send("users/" + admin.id + "/role", "PUT", { role: "user" });
  expect((await send("session")).role).toBe("user");
  expect(await send("admin/overview", "GET", undefined, 403)).toMatchObject({
    errorCode: "admin_only",
  });
  expect((await send("openai")).email.ready).toBe(true);
});

it("shares saved settings and resets across Variables, People, OpenAI and SMS", async () => {
  const send = preview();
  const setting = async (name: string) => {
    const { items }: Schema["VariablePageDto"] = await send("admin/variables");
    return items.find((item) => item.name === name);
  };
  const model = await setting("ENV_OPENAI_MODEL");
  expect(model?.source).toBe("environment");
  await send("admin/variables/ENV_OPENAI_MODEL", "PUT", { value: "demo-model" });
  expect((await send("openai")).sms.model).toBe("demo-model");
  expect((await setting("ENV_OPENAI_MODEL"))?.source).toBe("database");
  await send("admin/variables/ENV_OPENAI_MODEL", "DELETE");
  expect(await setting("ENV_OPENAI_MODEL")).toEqual(model);
  await send("admin/variables/ENV_MAX_USERS", "PUT", { value: "50" });
  expect((await send("users")).maxUsers).toBe(50);
  await send("admin/variables/ENV_SMS_STOP", "PUT", { value: "1" });
  expect((await send("admin/messages/sms")).stopped).toBe(true);
  await send("admin/variables/ENV_SMS_STOP", "DELETE");
  expect((await send("admin/messages/sms")).stopped).toBe(false);
});

it("uses the invoice amount and monthly budget in the SMS preview", async () => {
  const send = preview();
  const path = "admin/messages/sms";
  const charge = {
    month: "2026-12",
    category: "carrier",
    currency: "USD",
    amountMicros: 2_000_000,
  };
  await send(path + "/charges", "PUT", charge);
  await send("admin/variables/ENV_SMS_BUDGET", "PUT", { value: "300" });
  const { spending, usage }: Schema["SmsAdminDto"] = await send(path);
  expect(usage.find((row) => row.category === "carrier")?.actualMicros).toBe(charge.amountMicros);
  expect(spending).toMatchObject({ limitMicros: 3_000_000, exhausted: true });
});
