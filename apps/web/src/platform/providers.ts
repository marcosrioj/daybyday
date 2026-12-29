// What the browser must know about a provider before it leaves for the consent page. The server says which providers
// exist and runs the whole exchange, so adding one needs its consent page here and its sign-in button in sign-in.tsx.
const consentPages = new Map([["google", "https://accounts.google.com/o/oauth2/v2/auth"]]);

// Never accept a second destination from the address, and never follow one to another place.
export function consentUrl(provider: string, value: string) {
  const url = new URL(value);
  const callbacks = url.searchParams.getAll("redirect_uri");
  if (
    url.origin + url.pathname !== consentPages.get(provider) ||
    url.username ||
    url.password ||
    callbacks.length !== 1 ||
    callbacks[0] !== `${location.origin}/api/session/${provider}/callback`
  ) {
    throw new Error("Unexpected sign-in destination");
  }
  return url.href;
}

// The names of the providers whose web pages a record may link to. A link to any other host is never shown.
const webHosts = new Map([["google.com", "Google"]]);
export function webHostName({ hostname }: URL) {
  return webHosts.get(hostname.split(".").slice(-2).join(".")) ?? null;
}

// Who carries text messages, by the name that the server uses. Simulation has nobody.
const smsProviders = new Map([
  ["twilio", "Twilio"],
  ["simulated", "Simulation"],
]);
export const smsProvider = "Twilio";
export const smsProviderName = (provider: string) => smsProviders.get(provider) ?? provider;

// A message in the provider's own mail page, or null when it has none that opens one message.
export function mailLink(provider: string | null, account: string | null, messageId: string) {
  if (provider !== "google") return null;
  const user = account ? "?authuser=" + encodeURIComponent(account) : "";
  return `https://mail.google.com/mail/${user}#all/${encodeURIComponent(messageId)}`;
}

const outcomes = {
  signin: ["failed", "full", "limited", "unavailable"],
  integration: ["connected", "failed", "in-use"],
} as const;

export type ConsentOutcome =
  | { kind: "signin"; result: (typeof outcomes.signin)[number] }
  | { kind: "integration"; result: (typeof outcomes.integration)[number] };

// Only these markers are known. Anything else is a plain failure, and nothing from the address is shown.
export function consumeConsentOutcome(): ConsentOutcome | null {
  const query = new URLSearchParams(location.search);
  const kind = query.has("signin") ? "signin" : query.has("integration") ? "integration" : null;
  if (!kind) return null;
  history.replaceState(null, "", location.pathname);
  const value = query.get(kind);
  const result = outcomes[kind].find((item) => item === value) ?? "failed";
  return { kind, result } as ConsentOutcome;
}
