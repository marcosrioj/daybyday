import { describe, expect, it } from "vitest";
import { gmailLink, mailProblem } from "../src/domains/settings/mail-problems";

describe("mail problems", () => {
  it("explains known codes with an action where the owner can fix them", () => {
    expect(mailProblem("chatgpt_quota")).toMatchObject({
      title: "ChatGPT plan limit reached",
      tone: "red",
      action: { href: "https://chatgpt.com/#settings/Usage" },
    });
    expect(mailProblem("chatgpt_timeout").action).toEqual({
      label: "Open ChatGPT settings",
      tab: "chatgpt",
    });
    expect(mailProblem("gmail_disconnected").action).toMatchObject({ tab: "google" });
    expect(mailProblem("history_expired")).toMatchObject({ tone: "amber" });
    expect(mailProblem("history_expired").action).toBeUndefined();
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
