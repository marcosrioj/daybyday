import { useState } from "react";
import { useLocale } from "../../providers/preferences";
import { ContextHint, Dialog } from "../../shared/ui/controls";
import type { BackupReport } from "../../shared/types/contracts";

export function Recovery({ data }: { data: BackupReport }) {
  const { t, stamp, intl } = useLocale();
  const [open, setOpen] = useState(false);
  const [selected, setSelected] = useState("");
  const completed = data.items.filter(
    (item) =>
      item.status === "completed" &&
      /^[\da-f]{8}(?:-[\da-f]{4}){3}-[\da-f]{12}$/i.test(item.id),
  );
  const id =
    completed.find((row) => row.id === selected)?.id ?? completed[0]?.id;
  return (
    <>
      <button onClick={() => setOpen(true)}>
        {t("Ensaiar recuperação", "Rehearse recovery")}
      </button>
      {open && (
        <Dialog
          title={t("Ensaiar recuperação", "Rehearse recovery")}
          close={() => setOpen(false)}
        >
          <div className="stack">
            <p>
              {t(
                "Execute os comandos na raiz do projeto. O ensaio usa uma instalação descartável. O banco ativo fica intacto.",
                "Run the commands from the project root. The rehearsal uses an isolated instance. The active database stays intact.",
              )}
            </p>
            {id ? (
              <label>
                {t("Cópia local", "Local backup")}
                <select
                  value={id}
                  onChange={(e) => setSelected(e.target.value)}
                >
                  {completed.map((row) => (
                    <option key={row.id} value={row.id}>
                      {stamp(row.requestedUtc)} ·{" "}
                      {intl.formatNumber(row.sizeBytes ?? 0)} B · {row.id}
                    </option>
                  ))}
                </select>
              </label>
            ) : (
              <ContextHint>
                {t(
                  "Crie uma cópia ou localize o UUID na saída de ./daybyday status.",
                  "Create a backup or find its UUID in ./daybyday status.",
                )}
              </ContextHint>
            )}
            <ol className="steps">
              <li>
                {t(
                  "Confira a assinatura e a integridade do arquivo.",
                  "Verify the signature and file integrity.",
                )}
                <code>./daybyday verify {id ?? "UUID"}</code>
              </li>
              <li>
                {t(
                  "Conecte o kit offline. Substitua o exemplo pelo caminho absoluto do kit.",
                  "Connect the offline kit. Replace the example with the absolute path to your kit.",
                )}
                <code>
                  ./daybyday restore --dry-run {id ?? "UUID"} --kit "/media/kit"
                </code>
              </li>
              <li>
                {t(
                  "Confira o resultado no terminal e remova a mídia do kit. Interrompa a recuperação se qualquer verificação falhar.",
                  "Check the terminal result and remove the kit media. Stop recovery if any check fails.",
                )}
              </li>
            </ol>
            <ContextHint>
              {t(
                "A tela não recebe chaves de restauração nem registra o resultado do ensaio.",
                "This screen receives no recovery keys and does not record the rehearsal result.",
              )}{" "}
              · docs/operations/recovery.md
            </ContextHint>
          </div>
        </Dialog>
      )}
    </>
  );
}
