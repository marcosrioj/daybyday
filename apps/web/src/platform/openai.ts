// DayByDay reaches OpenAI through a ChatGPT plan sign-in or an OpenAI Platform API key.
export const openAiProviders = ["chatgpt", "platform"] as const;
export type OpenAiProvider = (typeof openAiProviders)[number];

const providers = new Map<string, string>([
  ["chatgpt", "ChatGPT plan"],
  ["platform", "OpenAI Platform"],
]);

export const providerLabel = (provider: string) => providers.get(provider) ?? provider;

export const platformLinks = {
  keys: "https://platform.openai.com/api-keys",
  limits: "https://platform.openai.com/settings/organization/limits",
  usage: "https://platform.openai.com/usage",
} as const;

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

// API keys start with sk-. The server checks the key with OpenAI before saving it.
export const platformKeyShape = /^sk-[A-Za-z0-9_-]{20,300}$/;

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
