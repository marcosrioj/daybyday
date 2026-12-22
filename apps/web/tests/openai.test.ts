import { describe, expect, it } from "vitest";
import { effortLabel, platformLinks } from "../src/platform/openai";

describe("OpenAI settings", () => {
  it("names reasoning levels in plain language", () => {
    expect(["", "none", "low", "xhigh", "max", "custom"].map(effortLabel)).toEqual([
      "Model default",
      "None",
      "Low",
      "Extra high",
      "Maximum",
      "custom",
    ]);
  });

  it("links only to OpenAI Platform pages", () => {
    for (const link of Object.values(platformLinks))
      expect(new URL(link).origin).toBe("https://platform.openai.com");
  });
});
