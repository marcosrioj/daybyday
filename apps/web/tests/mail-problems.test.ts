import { describe, expect, it } from "vitest";
import { mailProblem } from "../src/domains/settings/mail-problems";

describe("mail problems", () => {
  it("explains known codes with an action where someone can fix them", () => {
    expect(mailProblem("openai_quota")).toMatchObject({
      title: "OpenAI credit or limit reached",
      action: { href: "https://platform.openai.com/usage" },
    });
    expect(mailProblem("openai_timeout").action).toEqual({
      label: "Open OpenAI status",
      admin: "openai",
    });
    expect(mailProblem("openai_key_required").action).toMatchObject({ admin: "openai" });
    expect(mailProblem("mail_disconnected").action).toMatchObject({ tab: "integrations" });
    expect(mailProblem("history_expired")).toMatchObject({ tone: "amber" });
    expect(mailProblem("history_expired").action).toBeUndefined();
  });

  it("tells a missing OpenAI key from a missing model", () => {
    for (const [code, title] of [
      ["openai_key_required", "OpenAI is not set up"],
      ["openai_model_required", "No OpenAI model is set"],
    ] as const)
      expect(mailProblem(code)).toMatchObject({ title, action: { admin: "openai" } });
  });

  it("explains an unreachable mailbox the same way for either code", () => {
    expect(mailProblem("mail_unavailable")).toBe(mailProblem("provider_unavailable"));
  });

  it("falls back to a generic failure for unknown or inherited names", () => {
    for (const code of ["sample_unknown", "constructor", "toString"])
      expect(mailProblem(code)).toMatchObject({
        title: "A message could not be sorted",
        tone: "red",
      });
  });
});
