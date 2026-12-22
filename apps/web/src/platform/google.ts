// The server owns the OAuth exchange. Never accept a second destination from the URL.
export function googleConsentUrl(value: string) {
  const url = new URL(value);
  const callbacks = url.searchParams.getAll("redirect_uri");
  if (
    url.origin !== "https://accounts.google.com" ||
    url.pathname !== "/o/oauth2/v2/auth" ||
    url.username ||
    url.password ||
    callbacks.length !== 1 ||
    callbacks[0] !== location.origin + "/api/session/google/callback"
  ) {
    throw new Error("Unexpected sign-in destination");
  }
  return url.href;
}

export function consumeGoogleResult() {
  const query = new URLSearchParams(location.search);
  const result = query.get("google");
  if (!result) return null;
  history.replaceState(null, "", location.pathname);
  // Only these markers are known. Anything else is a plain failure and nothing from the URL is shown.
  return result === "connected" || result === "full" || result === "limited" ? result : "failed";
}
export type GoogleResult = ReturnType<typeof consumeGoogleResult>;
