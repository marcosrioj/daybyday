import { describe, expect, it } from "vitest";
import { gmailLink, mailProblem } from "../src/domains/settings/mail-problems";

describe("mail problems", () => {
  it("explains known codes with an action where the owner can fix them", () => {
    expect(mailProblem("openai_quota")).toMatchObject({
      title: "OpenAI credit or limit reached",
      action: { href: "https://platform.openai.com/usage" },
    });
    expect(mailProblem("openai_timeout").action).toEqual({
      label: "Open OpenAI settings",
      tab: "openai",
    });
    expect(mailProblem("openai_key_required").action).toMatchObject({ tab: "openai" });
    expect(mailProblem("gmail_disconnected").action).toMatchObject({ tab: "google" });
    expect(mailProblem("history_expired")).toMatchObject({ tone: "amber" });
    expect(mailProblem("history_expired").action).toBeUndefined();
  });

  it("explains an OpenAI host that is not set up with one message", () => {
    for (const code of ["openai_key_required", "openai_model_required", "openai_reasoning_invalid"])
      expect(mailProblem(code)).toMatchObject({
        title: "OpenAI is not set up",
        action: { tab: "openai" },
      });
  });

  it("no longer knows the ChatGPT codes", () => {
    for (const code of ["chatgpt_quota", "chatgpt_disconnected"])
      expect(mailProblem(code).title).toBe("A message could not be sorted");
  });

  it("falls back to a generic failure for unknown or inherited names", () => {
    for (const code of ["sample_unknown", "constructor", "toString"])
      expect(mailProblem(code)).toMatchObject({
        title: "A message could not be sorted",
        tone: "red",
      });
  });

  it("opens the failed message in the connected account", () => {
    expect(gmailLink("owner+mail@example.invalid", "18c0ffee")).toBe(
      "https://mail.google.com/mail/?authuser=owner%2Bmail%40example.invalid#all/18c0ffee",
    );
    expect(gmailLink(null, "18c0ffee")).toBe("https://mail.google.com/mail/#all/18c0ffee");
  });
});
