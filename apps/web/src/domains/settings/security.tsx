import { useState, type FormEvent } from "react";
import { LockKeyhole } from "lucide-react";
import { useVault, useWrite } from "../../providers/vault";
import { ContextHint } from "../../shared/ui/controls";
import { SecondFactor } from "../security/second-factor";

export function Security() {
  const { idleMinutes, changed } = useVault();
  const [mismatch, setMismatch] = useState(false);
  const { api, write, busy, error } = useWrite();

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = event.currentTarget;
    const fields = new FormData(form);
    if (fields.get("next") !== fields.get("repeat")) {
      setMismatch(true);
      form.querySelector<HTMLInputElement>('input[name="repeat"]')?.focus();
      return;
    }

    setMismatch(false);
    const passphrase = String(fields.get("current"));
    const newPassphrase = String(fields.get("next")) || passphrase;
    void write(
      () =>
        api.change({
          passphrase,
          newPassphrase,
          idleMinutes: Number(fields.get("idle")),
        }),
      changed,
      false,
    );
    form.reset();
  }

  return (
    <>
      <section className="panel">
        <div>
          <h2>Vault security</h2>
          <p>Lock after 1 to 60 minutes of inactivity. Saving locks the vault in every tab.</p>
        </div>
        <form autoComplete="off" className="stack" onSubmit={submit}>
          <div className="grid">
            <label>
              Idle minutes
              <input
                type="number"
                name="idle"
                min={1}
                max={60}
                step={1}
                defaultValue={idleMinutes}
                required
              />
            </label>
            <label>
              Current passphrase
              <input
                type="password"
                name="current"
                autoComplete="current-password"
                required
                minLength={16}
                maxLength={256}
              />
            </label>
            <label>
              Optional new passphrase
              <input
                type="password"
                name="next"
                autoComplete="new-password"
                minLength={16}
                maxLength={256}
                onChange={() => setMismatch(false)}
              />
            </label>
            <label>
              Repeat the new passphrase
              <input
                type="password"
                name="repeat"
                autoComplete="new-password"
                minLength={16}
                maxLength={256}
                aria-invalid={mismatch}
                aria-describedby={mismatch ? "passphrase-mismatch" : undefined}
                onChange={() => setMismatch(false)}
              />
            </label>
          </div>
          {mismatch && (
            <p id="passphrase-mismatch" role="alert">
              The passphrases must match.
            </p>
          )}
          <ContextHint>
            Use 16 to 256 characters with at least six distinct characters. Earlier backups retain
            the old passphrase.
          </ContextHint>
          {error && <p role="alert">{error}</p>}
          <div className="actions">
            <button disabled={busy} className="primary">
              <LockKeyhole aria-hidden="true" />
              Save and lock
            </button>
          </div>
        </form>
      </section>
      <SecondFactor />
    </>
  );
}
