import { describe, expect, it } from "vitest";
import {
  chatGptCallback,
  chatGptSignInUrl,
  effortLabel,
  platformKeyShape,
  providerLabel,
} from "../src/platform/openai";

describe("OpenAI settings", () => {
  it("accepts only the ChatGPT page with the fixed loopback callback", () => {
    const start = "https://auth.openai.com/api/accounts/authorize?redirect_uri=";
    const valid = start + encodeURIComponent(chatGptCallback) + "&state=fixture";
    expect(chatGptSignInUrl(valid)).toBe(valid);
    for (const invalid of [
      valid.replace("auth.openai.com", "auth.openai.com.invalid"),
      valid.replace("/api/accounts/authorize", "/authorize"),
      start + encodeURIComponent("http://127.0.0.1:1456/other"),
      start + encodeURIComponent("http://localhost:1456/auth/callback"),
      valid + "&redirect_uri=" + encodeURIComponent(chatGptCallback),
      "https://user:pass@auth.openai.com/api/accounts/authorize?redirect_uri=" +
        encodeURIComponent(chatGptCallback),
    ])
      expect(() => chatGptSignInUrl(invalid)).toThrow();
  });

  it("names connections and reasoning levels in plain language", () => {
    expect(["chatgpt", "platform", "other"].map(providerLabel)).toEqual([
      "ChatGPT plan",
      "OpenAI Platform",
      "other",
    ]);
    expect(["none", "low", "xhigh", "max", "custom"].map(effortLabel)).toEqual([
      "None",
      "Low",
      "Extra high",
      "Maximum",
      "custom",
    ]);
  });

  it("recognises the shape of a Platform API key before sending it", () => {
    expect(platformKeyShape.test("sk-proj-SYNTHETIC0000000000000000wxyz")).toBe(true);
    for (const invalid of [
      "",
      "sk-short",
      "pk-SYNTHETIC0000000000000000wxyz",
      "sk-SYNTHETIC 000000000000000",
    ])
      expect(platformKeyShape.test(invalid)).toBe(false);
  });
});
