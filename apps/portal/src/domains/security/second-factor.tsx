import { useEffect, useState, type FormEvent } from "react";
import { useQuery } from "@tanstack/react-query";
import { Fingerprint } from "lucide-react";
import { useVault, useWrite } from "../../providers/vault";
import { useLocale } from "../../providers/preferences";
import { State, ContextHint } from "../../shared/ui/controls";
import { supported } from "../../platform/webauthn";

export function SecondFactor() {
  const { t } = useLocale();
  const { changed } = useVault();
  const { api, write, busy, error } = useWrite();
  const [lifetime] = useState(() => new AbortController());
  useEffect(() => () => lifetime.abort(), [lifetime]);
  const query = useQuery({ queryKey: ["webauthn"], queryFn: api.factorStatus });
  const enabled = query.data?.enabled;
  function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const form = e.currentTarget;
    const passphrase = String(new FormData(form).get("passphrase"));
    form.reset();
    void write(
      () => api.configureFactor(passphrase, !enabled, lifetime.signal),
      changed,
      false,
    );
  }
  return (
    <section className="stack">
      <h2>
        <Fingerprint />
        {t("Segundo fator", "Second factor")} · WebAuthn
      </h2>
      <State
        pending={query.isPending}
        error={query.isError}
        retry={query.refetch}
      >
        <strong>
          {enabled ? t("Ativado", "Enabled") : t("Desativado", "Disabled")}
        </strong>
        <p>
          {t(
            "Cada desbloqueio exigirá a frase secreta e verificação no autenticador. Alterar esta configuração bloqueia o cofre.",
            "Each unlock requires your passphrase and authenticator verification. Changing this setting locks the vault.",
          )}
        </p>
        <ContextHint>
          {t(
            "Se perder o autenticador, será preciso restaurar uma cópia com o kit de recuperação. Teste a restauração antes de ativar o segundo fator.",
            "If you lose your authenticator, you’ll need a backup and your recovery kit. Test the restore process before enabling the second factor.",
          )}
        </ContextHint>
        {supported() ? (
          <form onSubmit={submit} autoComplete="off" className="stack">
            <label>
              {t("Confirmar frase secreta", "Confirm passphrase")}
              <input
                name="passphrase"
                type="password"
                required
                minLength={16}
                maxLength={256}
                autoComplete="current-password"
              />
            </label>
            {error && <p role="alert">{error}</p>}
            <button className="primary" disabled={busy}>
              {enabled
                ? t("Desativar segundo fator", "Disable second factor")
                : t("Ativar segundo fator", "Enable second factor")}
            </button>
          </form>
        ) : (
          <p role="alert">
            {t(
              "Use um navegador compatível com WebAuthn em HTTPS no localhost.",
              "Use a WebAuthn-compatible browser on HTTPS localhost.",
            )}
          </p>
        )}
      </State>
    </section>
  );
}
