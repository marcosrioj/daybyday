import { describe, expect, it } from "vitest";
import { messageProblem } from "../src/domains/messages/message-problems";

describe("problems with messages", () => {
  it("explains known codes with an action where someone can fix them", () => {
    expect(messageProblem("openai_quota")).toMatchObject({
      title: "OpenAI credit or limit reached",
      action: { href: "https://platform.openai.com/usage" },
    });
    expect(messageProblem("openai_timeout").action).toEqual({
      label: "Open OpenAI status",
      admin: "openai",
    });
    expect(messageProblem("openai_key_required").action).toMatchObject({ admin: "openai" });
    expect(messageProblem("email_disconnected").action).toMatchObject({
      settings: ["integrations"],
    });
    expect(messageProblem("messages_key_required").action).toMatchObject({
      settings: ["encryption"],
    });
    expect(messageProblem("history_expired")).toMatchObject({ tone: "amber" });
    expect(messageProblem("history_expired").action).toBeUndefined();
  });

  it("tells a missing OpenAI key from a missing model", () => {
    for (const [code, title] of [
      ["openai_key_required", "OpenAI is not set up"],
      ["openai_model_required", "No OpenAI model is set"],
    ] as const)
      expect(messageProblem(code)).toMatchObject({ title, action: { admin: "openai" } });
  });

  it("explains an unreachable mailbox the same way for either code", () => {
    expect(messageProblem("email_unavailable")).toBe(messageProblem("provider_unavailable"));
  });

  it("falls back to a generic failure for unknown or inherited names", () => {
    for (const code of ["sample_unknown", "constructor", "toString"])
      expect(messageProblem(code)).toMatchObject({
        title: "Something went wrong with a message",
        tone: "red",
      });
  });
});
