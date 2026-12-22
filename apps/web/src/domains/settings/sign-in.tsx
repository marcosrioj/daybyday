import { useState, useSyncExternalStore } from "react";
import googleSignIn from "../../assets/google-sign-in.png";
import { consentUrl, type ConsentOutcome } from "../../platform/providers";
import { useSession, useWrite } from "../../providers/session";
import { parseRoute, routeHash } from "../../shared/lib/route";
import { Mark } from "../../shared/ui/controls";
import { PrivacyStatement } from "./privacy";

// Providers with a brand rule for their button have a picture. The others get a plain button with their name.
const buttons = new Map([["google", { image: googleSignIn, width: 216, height: 48 }]]);

const refusals = {
  full: "This installation has reached its limit of accounts. Ask an admin to make room, then try again.",
  limited: "Too many new accounts were created recently. Try again in an hour.",
  failed: "The provider could not confirm sign-in. Try again with your account.",
} as const;

function useHash() {
  return useSyncExternalStore(
    (change) => {
      window.addEventListener("hashchange", change);
      return () => window.removeEventListener("hashchange", change);
    },
    () => location.hash,
  );
}

// One button for each provider that the host has set up.
export function SignIn({ outcome }: { outcome: ConsentOutcome | null }) {
  const { session } = useSession();
  const { api, write, busy, error } = useWrite();
  const [shown, setShown] = useState(outcome?.kind === "signin" ? outcome.result : null);
  const hash = useHash();
  if (hash === "#/privacy")
    return (
      <main className="entry">
        <PrivacyStatement />
        <p>
          <a href="#/">Back to sign in</a>
        </p>
      </main>
    );
  function start(provider: string) {
    if (busy || import.meta.env.DEV) return;
    setShown(null);
    const { page, path } = parseRoute(location.hash);
    void write(
      async () =>
        consentUrl(provider, await api.login({ provider, returnTo: "/" + routeHash(page, path) })),
      (url) => location.assign(url),
      false,
    );
  }
  const feedback = shown ? refusals[shown] : error;
  return (
    <main className="entry">
      <section className="panel stack" data-login={session.providers.length > 0}>
        <h1>
          <Mark />
        </h1>
        {session.providers.length === 0 && (
          <p role="status">
            Nobody can sign in yet. Whoever runs this host adds a sign-in provider and restarts it.
          </p>
        )}
        {session.providers.map(({ id, name }) => {
          const button = buttons.get(id);
          return (
            <button
              key={id}
              type="button"
              className={button ? "provider-sign-in" : "primary"}
              disabled={busy}
              onClick={() => start(id)}
            >
              {button ? (
                <img
                  src={button.image}
                  width={button.width}
                  height={button.height}
                  alt={`Sign in with ${name}`}
                />
              ) : (
                `Sign in with ${name}`
              )}
            </button>
          );
        })}
        {feedback && <p role="alert">{feedback}</p>}
        <p>
          <a href="#/privacy">Privacy statement</a>
        </p>
      </section>
    </main>
  );
}
