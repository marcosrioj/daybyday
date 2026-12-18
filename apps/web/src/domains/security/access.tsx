import { localInterface } from "../../shared/constants/app";
import { useState, useEffect, useRef, type FormEvent } from "react";
import { ArrowRight, LockKeyhole, Monitor } from "lucide-react";
import type { Session } from "../../shared/types/contracts";
import { authenticate, getSession, message } from "../../platform/api";
import { PlannerBlueprint } from "../../shared/ui/planner-blueprint";
import { ContextHint, Mark } from "../../shared/ui/controls";

export function Access({
  session,
  open,
  failed,
}: {
  session: Session;
  open: (value: Session, initialMcpKey?: string) => void;
  failed: boolean;
}) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const attempt = useRef<AbortController | null>(null);
  const setup = !session.initialized;
  useEffect(() => {
    const clear = () => {
      attempt.current?.abort();
      document.querySelector<HTMLFormElement>("#access")?.reset();
    };
    window.addEventListener("pagehide", clear);
    return () => window.removeEventListener("pagehide", clear);
  }, []);
  async function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    if (busy) return;
    const form = e.currentTarget;
    const fields = new FormData(form);
    const passphrase = String(fields.get("passphrase"));
    if (setup && passphrase !== fields.get("confirm")) {
      setError("The passphrases must match.");
      return;
    }
    setBusy(true);
    setError("");
    try {
      attempt.current = new AbortController();
      const signal = AbortSignal.any([attempt.current.signal, AbortSignal.timeout(120000)]);
      const current = await getSession();
      if (current.initialized !== session.initialized) {
        open({ ...current, unlocked: false });
        return;
      }
      const initialMcpKey = await authenticate(
        current.csrf,
        {
          passphrase,
          ...(setup
            ? {
                bootstrap: String(fields.get("bootstrap")).trim(),
                recoveryKey: String(fields.get("recoveryKey")).trim(),
              }
            : {}),
        },
        signal,
      );
      const next = await getSession();
      signal.throwIfAborted();
      if (!next.unlocked) throw new Error();
      open(next, initialMcpKey);
    } catch (e) {
      setError(message(e));
    } finally {
      form.reset();
      setBusy(false);
    }
  }
  if (setup && !localInterface)
    return (
      <main className="entry">
        <p>Create your vault on the host computer first.</p>
      </main>
    );
  return (
    <main className={setup ? "access setup" : "access"}>
      <div className="access-content">
        <Mark />
        <div className="access-body">
          <div className="icon-block">
            <LockKeyhole aria-hidden />
          </div>
          <h1>{setup ? "Create my vault" : "Unlock your vault"}</h1>
          <p>
            {setup
              ? "Enter the setup code from your terminal."
              : "Enter your passphrase to open your tasks, calendar and routines."}
          </p>
          <form id="access" className="stack" onSubmit={submit} autoComplete="off">
            {setup && (
              <>
                <label>
                  Setup code
                  <input name="bootstrap" required autoComplete="one-time-code" type="password" />
                </label>
                <label>
                  Vault recovery key
                  <input
                    name="recoveryKey"
                    aria-describedby="recovery-key-help"
                    required
                    type="password"
                    autoComplete="off"
                  />
                </label>
                <p id="recovery-key-help" className="hint">
                  To see your recovery key, run this in the project folder. Replace FOLDER with the
                  full path to your kit.
                  <code>./daybyday show-key --kit "FOLDER"</code>
                  Enter your kit passphrase only in the terminal.
                </p>
              </>
            )}
            <label>
              Passphrase
              <input
                type="password"
                name="passphrase"
                aria-describedby={setup ? "passphrase-hint" : undefined}
                autoComplete={setup ? "new-password" : "current-password"}
                minLength={16}
                maxLength={256}
                required
              />
            </label>
            {setup && (
              <>
                <p className="hint" id="passphrase-hint">
                  Choose 16 to 256 characters with at least 6 distinct characters. Keep your vault
                  passphrase separate from your kit passphrase and computer password.
                </p>
                <label>
                  Repeat passphrase
                  <input type="password" name="confirm" autoComplete="new-password" required />
                </label>
                <ContextHint>
                  Creating your vault also issues a read-only MCP key. It stays valid until you
                  replace or revoke it.
                </ContextHint>
              </>
            )}
            {failed && (
              <p role="alert">
                Screen protected. Could not confirm server lock. Check the service.
              </p>
            )}
            {error && <p role="alert">{error}</p>}
            <button className="primary" disabled={busy}>
              {busy ? "Checking…" : setup ? "Create and open" : "Open vault"}
              <ArrowRight />
            </button>
          </form>
          {!setup && (
            <details>
              <summary>Which passphrase do I use?</summary>
              <p>
                Use the passphrase you chose when you created this vault. Your kit passphrase is
                only for the terminal.
              </p>
            </details>
          )}
        </div>
        <footer className="local-label">
          <Monitor aria-hidden /> Local vault <span>{window.location.host}</span>
        </footer>
      </div>
      <PlannerBlueprint />
    </main>
  );
}
