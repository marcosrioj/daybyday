import { useState, useEffect, useRef, type FormEvent } from "react";
import { ArrowRight, LockKeyhole, ShieldCheck } from "lucide-react";
import type { Session } from "../../shared/types/contracts";
import { authenticate, getSession, message } from "../../platform/api";
import { ContextHint, Language, Mark } from "../../shared/ui/controls";
import { useLocale } from "../../providers/preferences";

export function Access({
  session,
  open,
  failed,
}: {
  session: Session;
  open: (value: Session) => void;
  failed: boolean;
}) {
  const { t } = useLocale();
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
      setError(
        t("As frases precisam ser iguais.", "The passphrases must match."),
      );
      return;
    }
    setBusy(true);
    setError("");
    try {
      attempt.current = new AbortController();
      const signal = AbortSignal.any([
        attempt.current.signal,
        AbortSignal.timeout(120000),
      ]);
      const current = await getSession();
      if (current.initialized !== session.initialized) {
        open({ ...current, unlocked: false });
        return;
      }
      await authenticate(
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
      if (!next.unlocked) throw new Error();
      open(next);
    } catch (e) {
      setError(message(e, t));
    } finally {
      form.reset();
      setBusy(false);
    }
  }
  return (
    <main className="entry">
      <section className="access-panel">
        <div className="landscape">
          <Mark />
        </div>
        <div className="access-content">
          <div className="bar">
            <span className="eyebrow">
              <LockKeyhole />
              {t("Cofre local", "Local vault")}
            </span>
            <Language />
          </div>
          <h1>
            {setup
              ? t("Criar meu cofre", "Create my vault")
              : t("Desbloquear", "Unlock")}
          </h1>
          <p>
            {setup
              ? t(
                  "Use o código do terminal e a chave no arquivo “key” do kit offline. Nunca informe o arquivo “identity”. Guarde o kit fora deste computador.",
                  "Use the terminal code and the offline kit’s “key” file. Never submit the “identity” file. Keep the kit off this computer.",
                )
              : t(
                  "Digite sua frase secreta para acessar a agenda, as tarefas e as notas.",
                  "Enter your passphrase to open your calendar, tasks and notes.",
                )}
          </p>
          <form
            id="access"
            className="stack"
            onSubmit={submit}
            autoComplete="off"
          >
            {setup && (
              <>
                <label>
                  {t("Código de configuração", "Setup code")}
                  <input
                    name="bootstrap"
                    required
                    autoComplete="one-time-code"
                    type="password"
                  />
                </label>
                <label>
                  {t("Chave de recuperação do cofre", "Vault recovery key")}
                  <input
                    name="recoveryKey"
                    required
                    type="password"
                    autoComplete="off"
                  />
                </label>
              </>
            )}
            <label>
              {t("Frase secreta", "Passphrase")}
              <input
                type="password"
                name="passphrase"
                autoComplete={setup ? "new-password" : "current-password"}
                minLength={16}
                maxLength={256}
                required
              />
            </label>
            {setup && (
              <>
                <ContextHint>
                  {t(
                    "Escolha de 16 a 256 caracteres, com pelo menos 6 diferentes. Use uma frase diferente da senha do computador.",
                    "Choose 16 to 256 characters with at least 6 distinct characters. Use a phrase different from your computer password.",
                  )}
                </ContextHint>
                <label>
                  {t("Repetir a frase", "Repeat passphrase")}
                  <input
                    type="password"
                    name="confirm"
                    autoComplete="new-password"
                    required
                  />
                </label>
              </>
            )}
            {failed && (
              <p role="alert">
                {t(
                  "Tela protegida. Não foi possível confirmar o bloqueio no servidor. Verifique o serviço.",
                  "Screen protected. Could not confirm server lock. Check the service.",
                )}
              </p>
            )}
            {error && <p role="alert">{error}</p>}
            <button className="primary" disabled={busy}>
              {busy
                ? t("Verificando…", "Checking…")
                : setup
                  ? t("Criar e abrir", "Create and open")
                  : t("Abrir cofre", "Open vault")}
              <ArrowRight />
            </button>
          </form>
          <p className="privacy">
            <ShieldCheck />
            {t(
              "Os dados ficam cifrados neste computador.",
              "Data stays encrypted on this computer.",
            )}
          </p>
        </div>
      </section>
    </main>
  );
}
