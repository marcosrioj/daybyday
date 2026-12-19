// The server starts the attempt. Only the fixed provider page and loopback callback are accepted.
export const chatGptCallback = "http://127.0.0.1:1456/auth/callback";

export function chatGptSignInUrl(value: string) {
  const url = new URL(value);
  const callbacks = url.searchParams.getAll("redirect_uri");
  if (
    url.origin !== "https://auth.openai.com" ||
    url.pathname !== "/api/accounts/authorize" ||
    url.username ||
    url.password ||
    callbacks.length !== 1 ||
    callbacks[0] !== chatGptCallback
  ) {
    throw new Error("Unexpected sign-in destination");
  }
  return url.href;
}

const efforts = new Map([
  ["none", "None"],
  ["minimal", "Minimal"],
  ["low", "Low"],
  ["medium", "Medium"],
  ["high", "High"],
  ["xhigh", "Extra high"],
  ["max", "Maximum"],
]);

export const effortLabel = (effort: string) => efforts.get(effort) ?? effort;
