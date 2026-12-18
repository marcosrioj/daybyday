import { client, message } from "./api";
import type { Session } from "../shared/types/contracts";

export const googleRedirect = "https://localhost:7443/";
export function isGoogleHost() {
  return location.origin + "/" === googleRedirect;
}

export function googleConsentUrl(value: string) {
  const url = new URL(value);
  if (
    url.origin !== "https://accounts.google.com" ||
    url.pathname !== "/o/oauth2/v2/auth" ||
    url.username ||
    url.password ||
    url.searchParams.getAll("redirect_uri").length !== 1 ||
    url.searchParams.get("redirect_uri") !== googleRedirect
  ) {
    throw new Error("Unexpected authorization destination");
  }
  return url.href;
}

export function takeGoogleRedirect() {
  const query = new URLSearchParams(location.search);
  if (!query.has("code") && !query.has("error") && !query.has("state")) return;
  history.replaceState(null, "", location.pathname);
  if (!isGoogleHost() || location.pathname !== "/") return;
  return {
    code: query.has("error") ? null : query.get("code"),
    state: query.get("state"),
  };
}

export async function finishGoogleRedirect(
  session: Session,
  redirect: NonNullable<ReturnType<typeof takeGoogleRedirect>>,
) {
  if (!session.unlocked) return "Your vault locked. Connect Google again.";
  const { code, state } = redirect;
  if (!code || !state) return "Google authorization was cancelled. No changes were made.";
  const api = client(session, () => {});
  try {
    if (await api.connectGoogle(code, state)) return "Google Tasks and Google Calendar connected.";
    return "Google authorization could not be confirmed.";
  } catch (error) {
    return message(error);
  } finally {
    api.dispose();
  }
}
