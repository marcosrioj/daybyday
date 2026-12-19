import { describe, expect, it } from "vitest";
import { chatGptCallback, chatGptSignInUrl, effortLabel } from "../src/platform/chatgpt";

describe("ChatGPT sign-in", () => {
  it("accepts only the provider page with the fixed loopback callback", () => {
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

  it("names reasoning levels in plain language", () => {
    expect(["none", "low", "xhigh", "max", "custom"].map(effortLabel)).toEqual([
      "None",
      "Low",
      "Extra high",
      "Maximum",
      "custom",
    ]);
  });
});
