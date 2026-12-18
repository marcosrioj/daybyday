import { SecondFactor } from "../security/second-factor";
import { Connections } from "./connections";
import { Recovery } from "./recovery";
import { useState, useMemo, type FormEvent } from "react";
import { useQuery } from "@tanstack/react-query";
import {
  tableFeatures,
  createColumnHelper,
  useTable,
} from "@tanstack/react-table";
import {
  DatabaseBackup,
  Globe,
  KeyRound,
  LockKeyhole,
  Shield,
} from "lucide-react";
import { useVault, useWrite } from "../../providers/vault";
import { useLocale } from "../../providers/preferences";
import { SettingsLayout } from "../../shared/layout/page-layouts";
import {
  ContextHint,
  Dialog,
  State,
  Status,
  ZonePicker,
} from "../../shared/ui/controls";
import type { BackupReport } from "../../shared/types/contracts";
import { locales } from "../../shared/constants/app";

type Copy = BackupReport["items"][number];
const features = tableFeatures({});
const helper = createColumnHelper<typeof features, Copy>();
function History({ data }: { data: Copy[] }) {
  const { intl, t } = useLocale();
  const columns = useMemo(
    () =>
      helper.columns([
        helper.accessor("requestedUtc", {
          header: t("Pedido", "Request"),
          cell: (cell) =>
            intl.formatDate(cell.getValue(), {
              dateStyle: "short",
              timeStyle: "short",
            }),
        }),
        helper.accessor("status", {
          header: t("Estado", "State"),
          cell: (cell) => <Status status={cell.getValue()} />,
        }),
        helper.accessor("sizeBytes", {
          header: t("Bytes", "Bytes"),
          cell: (cell) =>
            cell.getValue() === null
              ? "—"
              : intl.formatNumber(cell.getValue()!),
        }),
      ]),
    [intl, t],
  );
  const table = useTable({ features, columns, data });
  return (
    <table>
      <thead>
        {table.getHeaderGroups().map((group) => (
          <tr key={group.id}>
            {group.headers.map((header) => (
              <th key={header.id}>
                <table.FlexRender header={header} />
              </th>
            ))}
          </tr>
        ))}
      </thead>
      <tbody>
        {table.getRowModel().rows.map((row) => (
          <tr key={row.id}>
            {row.getAllCells().map((cell) => (
              <td key={cell.id}>
                <table.FlexRender cell={cell} />
              </td>
            ))}
          </tr>
        ))}
      </tbody>
    </table>
  );
}
function Backups() {
  const { t, stamp } = useLocale();
  const { api, write, busy, error } = useWrite();
  const query = useQuery({
    queryKey: ["backups"],
    queryFn: api.backups,
    refetchInterval: 5000,
  });
  const data = query.data;
  const last = data?.items.find(
    (i) => i.status === "completed" && i.completedUtc,
  );
  const next =
    data && last?.completedUtc
      ? new Date(Date.parse(last.completedUtc) + data.hours * 3600000)
      : null;
  const inProgress = data?.items.some((i) =>
    ["queued", "running"].includes(i.status),
  );
  return (
    <State
      pending={query.isPending}
      error={query.isError}
      retry={query.refetch}
    >
      {data && (
        <section className="stack">
          <h2>
            <DatabaseBackup />
            {t("Backup local", "Local backup")}
          </h2>
          <p>
            {t("Pasta no computador", "Folder on this computer")}
            <br />
            <strong>{data.path}</strong>
          </p>
          <p>
            {t("Último sucesso", "Last success")} ·{" "}
            {last?.completedUtc
              ? stamp(last.completedUtc)
              : t("Sem registro", "No record")}
          </p>
          {last && <small>{last.id}</small>}
          <p>
            {t("Próxima cópia estimada", "Next estimated backup")} ·{" "}
            {next
              ? stamp(next.toISOString())
              : t("Após a primeira cópia", "After the first backup")}{" "}
            ({data.hours} h)
          </p>
          {next && Date.now() > +next && (
            <span className="danger">
              {t("Backup em atraso", "Backup overdue")}
            </span>
          )}
          <button
            disabled={busy || inProgress}
            className="primary"
            onClick={() => void write(api.backup)}
          >
            {inProgress
              ? t("Em andamento", "In progress")
              : t("Fazer backup agora", "Back up now")}
          </button>
          {error && <p role="alert">{error}</p>}
          <ContextHint>
            {t(
              "OneDrive desconectado. A criação do arquivo não comprova a recuperação. Use o kit offline para ensaiar a restauração no terminal.",
              "OneDrive disconnected. Creating the file does not verify recovery. Use the offline kit to rehearse recovery in the terminal.",
            )}
          </ContextHint>
          <Recovery data={data} />
          <History data={data.items} />
        </section>
      )}
    </State>
  );
}
function Security() {
  const { idleMinutes, changed } = useVault();
  const [mismatch, setMismatch] = useState(false);
  const { t } = useLocale();
  const { api, write, busy, error } = useWrite();
  function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const form = e.currentTarget;
    const fields = new FormData(form);
    const passphrase = String(fields.get("current"));
    const newPassphrase = String(fields.get("next")) || passphrase;
    if (fields.get("next") !== fields.get("repeat")) {
      setMismatch(true);
      form.querySelector<HTMLInputElement>('input[name="repeat"]')?.focus();
      return;
    }
    setMismatch(false);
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
    <section className="stack">
      <h2>
        <Shield />
        {t("Segurança", "Security")}
      </h2>
      <form autoComplete="off" className="stack" onSubmit={submit}>
        <label>
          {t("Minutos de inatividade", "Idle minutes")}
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
          {t("Frase secreta atual", "Current passphrase")}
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
          {t("Nova frase opcional", "Optional new passphrase")}
          <input
            type="password"
            name="next"
            autoComplete="new-password"
            minLength={16}
            maxLength={256}
          />
        </label>
        <label>
          {t("Repetir a nova frase", "Repeat the new passphrase")}
          <input
            type="password"
            name="repeat"
            autoComplete="new-password"
            minLength={16}
            maxLength={256}
            aria-invalid={mismatch}
          />
        </label>
        {mismatch && (
          <p role="alert">
            {t("As frases precisam ser iguais.", "The passphrases must match.")}
          </p>
        )}
        <ContextHint>
          {t(
            "Use pelo menos 16 caracteres. A sessão será encerrada. Cópias anteriores continuam com a frase antiga.",
            "Use at least 16 characters. The session will end. Earlier backups retain the old passphrase.",
          )}
        </ContextHint>
        {error && <p role="alert">{error}</p>}
        <button disabled={busy} className="primary">
          <LockKeyhole />
          {t("Salvar e bloquear", "Save and lock")}
        </button>
      </form>
    </section>
  );
}
function Muse() {
  const { api, write, error, busy } = useWrite();
  const query = useQuery({ queryKey: ["muse"], queryFn: api.muse });
  const { t, stamp } = useLocale();
  const [token, setToken] = useState("");
  const enabled = query.data?.enabled;
  function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const value = new FormData(e.currentTarget);
    const button = (e.nativeEvent as SubmitEvent).submitter;
    const grant = button?.getAttribute("value") === "grant";
    void write(
      () => api.grant(String(value.get("current")), grant),
      (data) => setToken(grant ? data.token : ""),
    );
    e.currentTarget.reset();
  }
  return (
    <State
      pending={query.isPending}
      error={query.isError}
      retry={query.refetch}
    >
      <section className="stack">
        <h2>
          <KeyRound />
          Muse · MCP
        </h2>
        <p>
          {enabled && query.data?.expiresUtc
            ? t("Expira em ", "Expires ") + stamp(query.data.expiresUtc)
            : t("Acesso desativado", "Access disabled")}
        </p>
        <p>
          {t(
            "Somente resumo de hoje (today.read), por 24 horas, com o cofre aberto. Uma nova chave invalida a anterior.",
            "Today summary only (today.read) for 24 hours while unlocked. A new key replaces the previous one.",
          )}
        </p>
        <ContextHint>
          {t(
            "Requer cliente local compatível com Bearer e Streamable HTTP. O acesso pela nuvem está desativado.",
            "Requires a local client with Bearer and Streamable HTTP support. Cloud access is disabled.",
          )}
        </ContextHint>
        <code>{location.origin}/api/mcp</code>
        <form className="stack" autoComplete="off" onSubmit={submit}>
          <label>
            {t("Frase secreta", "Passphrase")}
            <input
              required
              type="password"
              name="current"
              autoComplete="current-password"
            />
          </label>
          {error && <p role="alert">{error}</p>}
          <div className="actions flex-wrap">
            <button value="grant" className="primary" disabled={busy}>
              {enabled
                ? t("Rotacionar chave", "Rotate key")
                : t("Autorizar e gerar chave", "Authorize and issue key")}
            </button>
            {enabled && (
              <button value="revoke" disabled={busy}>
                {t("Revogar", "Revoke")}
              </button>
            )}
          </div>
        </form>
        {token && (
          <Dialog
            title={t("Chave de uso local", "Local key")}
            close={() => setToken("")}
          >
            <p>
              {t(
                "A chave aparece uma única vez. Use apenas no cliente autorizado.",
                "Shown only once. Use only with the authorized client.",
              )}
            </p>
            <code>{token}</code>
          </Dialog>
        )}
      </section>
    </State>
  );
}
export function Settings({ backup = false }: { backup?: boolean }) {
  const { t, zone, setZone, locale, setLocale } = useLocale();
  const [tab, setTab] = useState(backup ? 2 : 0);
  const tabs = [
    t("Preferências", "Preferences"),
    t("Segurança", "Security"),
    t("Backups", "Backups"),
    t("Integrações", "Integrations"),
    "Muse · MCP",
  ];
  return (
    <SettingsLayout
      nav={tabs.map((item, i) => (
        <button
          key={item}
          aria-current={i === tab ? "page" : undefined}
          onClick={() => setTab(i)}
        >
          {item}
        </button>
      ))}
    >
      {tab === 0 && (
        <section className="stack">
          <h2>
            <Globe />
            {t("Preferências", "Preferences")}
          </h2>
          <label>
            {t("Idioma", "Language")}
            <select
              value={locale}
              onChange={(e) =>
                setLocale(e.target.value === "pt-BR" ? locales[0] : locales[1])
              }
            >
              <option value="pt-BR">Português (Brasil)</option>
              <option value="en-CA">English (Canada)</option>
            </select>
          </label>
          <ZonePicker zone={zone} onChange={setZone} />
          <ContextHint>
            {t(
              "As preferências ficam neste navegador. O fuso das rotinas é configurado separadamente.",
              "Preferences stay in this browser. Each routine has its own time zone.",
            )}
          </ContextHint>
          <p>
            {t(
              "Para buscar, pressione Ctrl + K ou ⌘ + K. Use Esc para fechar as janelas.",
              "Press Ctrl + K or ⌘ + K to search. Use Esc to close dialogs.",
            )}
          </p>
        </section>
      )}
      {tab === 1 && (
        <>
          <Security />
          <SecondFactor />
        </>
      )}
      {tab === 2 && <Backups />}
      {tab === 3 && <Connections />}
      {tab === 4 && <Muse />}
    </SettingsLayout>
  );
}
