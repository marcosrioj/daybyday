import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import {
  CalendarClock,
  Copy,
  FlaskConical,
  Pause,
  Play,
  Pencil,
  Save,
} from "lucide-react";
import { useLocale, type Translator } from "../../providers/preferences";
import { useVault, useWrite } from "../../providers/vault";
import type { Routine, Run } from "../../shared/types/contracts";
import {
  ConfirmAction,
  ContextHint,
  Dialog,
  State,
  Status,
  ZonePicker,
} from "../../shared/ui/controls";
import { ListLayout } from "../../shared/layout/page-layouts";

function purpose(r: Routine, t: Translator) {
  return {
    plan: t(
      "Consulta tarefas e horários para localizar conflitos.",
      "Checks tasks and calendar entries for conflicts.",
    ),
    review: t(
      "Propõe novos prazos para pendências. A aplicação requer aprovação.",
      "Proposes new deadlines. Applying the changes requires approval.",
    ),
    weekly: t(
      "Cria uma nota com o resumo da semana.",
      "Creates a note with the weekly summary.",
    ),
  }[r.kind];
}
function EditRoutine({ data, close }: { data: Routine; close: () => void }) {
  const { t, intl } = useLocale();
  const { api, write, error, busy } = useWrite();
  const [item, setItem] = useState(data);
  const [preview, setPreview] = useState<string[]>([]);
  const [pattern, setPattern] = useState("manual");
  const [at, setAt] = useState("08:00");
  function update(cron: string, zone = item.zone) {
    setItem({ ...item, cron, zone });
    setPreview([]);
  }
  function compose(time: string, repeat: string) {
    setAt(time);
    setPattern(repeat);
    if (repeat === "manual" || !time) return;
    const [h, m] = time.split(":").map(Number);
    update(m + " " + h + " * * " + repeat);
  }
  return (
    <Dialog title={t("Programar rotina", "Schedule routine")} close={close}>
      <form
        className="stack"
        autoComplete="off"
        onSubmit={(e) => {
          e.preventDefault();
          void write(() => api.saveRoutine(item), close);
        }}
      >
        <label>
          {t("Nome", "Name")}
          <input
            value={item.name}
            maxLength={80}
            required
            onChange={(e) => setItem({ ...item, name: e.target.value })}
          />
        </label>
        <p>{purpose(item, t)}</p>
        <div className="pair">
          <label>
            {t("Repetir", "Repeat")}
            <select
              value={pattern}
              onChange={(e) => compose(at, e.target.value)}
            >
              <option value="manual">
                {t("Cron avançado", "Advanced cron")}
              </option>
              <option value="*">{t("Todo dia", "Daily")}</option>
              <option value="1-5">
                {t("Segunda a sexta", "Monday to Friday")}
              </option>
              <option value="1">{t("Toda segunda", "Mondays")}</option>
              <option value="0">{t("Todo domingo", "Sundays")}</option>
            </select>
          </label>
          {pattern === "manual" ? (
            <label>
              Cron
              <input
                value={item.cron}
                maxLength={128}
                required
                onChange={(e) => update(e.target.value)}
              />
            </label>
          ) : (
            <label>
              {t("Hora", "Time")}
              <input
                type="time"
                required
                value={at}
                onChange={(e) => compose(e.target.value, pattern)}
              />
            </label>
          )}
        </div>
        <ContextHint>
          {t(
            "Cron de 5 campos. Minuto, hora, dia, mês e dia da semana.",
            "Five-field cron. Minute, hour, day, month and day of week.",
          )}
        </ContextHint>
        <ZonePicker
          zone={item.zone}
          onChange={(zone) => update(item.cron, zone)}
        />
        <button
          type="button"
          onClick={() =>
            void write(
              () => api.preview(item.cron, item.zone),
              setPreview,
              false,
            )
          }
          disabled={busy}
        >
          {t("Ver próximos cinco horários", "Preview next five times")}
        </button>
        <ol>
          {preview.map((iso) => (
            <li key={iso}>
              {intl.formatDate(iso, {
                timeZone: item.zone,
                dateStyle: "medium",
                timeStyle: "long",
              })}
            </li>
          ))}
        </ol>
        {error && <p role="alert">{error}</p>}
        <button className="primary" disabled={busy}>
          <Save />
          {t("Salvar", "Save")}
        </button>
      </form>
    </Dialog>
  );
}

function Template({
  routine: r,
  onRun,
  edit,
}: {
  routine: Routine;
  onRun: () => void;
  edit: (r: Routine) => void;
}) {
  const { t, stamp } = useLocale();
  const { api, busy, write } = useWrite();
  return (
    <section className="stack">
      <div className="bar flex-wrap">
        <h2>{r.name}</h2>
        <span>
          {r.paused ? t("Pausada", "Paused") : t("Ativa", "Active")} · v
          {r.version}
        </span>
      </div>
      <p>{purpose(r, t)}</p>
      <p className="hint">
        {r.cron} · {r.zone}
      </p>
      {!r.paused && r.nextUtc[0] && (
        <p className="accent">
          {t("Próxima execução", "Next run")} · {stamp(r.nextUtc[0])}
        </p>
      )}
      <div className="actions flex-wrap">
        <button
          onClick={() => void write(() => api.run(r, true), onRun)}
          disabled={busy}
        >
          <FlaskConical />
          {t("Simular", "Simulate")}
        </button>
        <ConfirmAction
          title={t("Executar agora", "Run now")}
          description={<p>{purpose(r, t)}</p>}
          busy={busy}
          commit={() => void write(() => api.run(r, false), onRun)}
        />
        <button
          onClick={() =>
            void write(() => api.saveRoutine({ ...r, paused: !r.paused }))
          }
          disabled={busy}
        >
          {r.paused ? (
            <>
              <Play />
              {t("Ativar", "Enable")}
            </>
          ) : (
            <>
              <Pause />
              {t("Pausar", "Pause")}
            </>
          )}
        </button>
        <button onClick={() => edit(r)}>
          <Pencil />
          {t("Editar", "Edit")}
        </button>
        <button
          onClick={() =>
            edit({
              ...r,
              id: crypto.randomUUID(),
              name: r.name.slice(0, 72) + " (2)",
              version: 0,
              paused: true,
            })
          }
        >
          <Copy />
          {t("Duplicar", "Duplicate")}
        </button>
      </div>
    </section>
  );
}
export function Templates({
  routines,
  onRun,
}: {
  routines: Routine[];
  onRun: () => void;
}) {
  const [editor, setEditor] = useState<Routine | null>(null);
  const { t } = useLocale();
  return (
    <div className="stack">
      <p className="notice">
        <CalendarClock />
        {t(
          "As simulações usam dados fictícios. Nenhum dado sai do computador. Com o cofre bloqueado, as rotinas aguardam o desbloqueio.",
          "Simulations use sample data. No data leaves this computer. Routines wait while the vault is locked.",
        )}
      </p>
      {routines.map((r) => (
        <Template routine={r} onRun={onRun} edit={setEditor} key={r.id} />
      ))}
      {editor && <EditRoutine data={editor} close={() => setEditor(null)} />}
    </div>
  );
}
function Execution({ run, name }: { run: Run; name?: string }) {
  const { t, stamp } = useLocale();
  const { api, busy, write } = useWrite();
  const approval = run.status === "waiting_for_approval";
  return (
    <section className="stack">
      <div className="bar flex-wrap">
        <h2>{name ?? t("Rotina", "Routine")}</h2>
        <Status status={run.status} />
      </div>
      <p>
        {stamp(run.scheduledUtc)}
        {run.finishedUtc && " → " + stamp(run.finishedUtc)}
      </p>
      <div className="summary">{run.summary}</div>
      <small>
        {t("Execução", "Run")} · {run.id}
      </small>
      {approval && (
        <ContextHint>
          {t(
            "Confira os prazos antes de autorizar. A proposta expira após uma hora.",
            "Review deadlines before authorizing. The proposal expires after one hour.",
          )}
        </ContextHint>
      )}
      {approval && (
        <div className="actions flex-wrap">
          <ConfirmAction
            title={t("Aprovar", "Approve")}
            description={<div className="summary">{run.summary}</div>}
            busy={busy}
            commit={() => void write(() => api.decide(run, "approve"))}
          />
          <button
            disabled={busy}
            onClick={() => void write(() => api.decide(run, "reject"))}
          >
            {t("Rejeitar", "Reject")}
          </button>
        </div>
      )}
      {["queued", "waiting_for_unlock"].includes(run.status) && (
        <button
          disabled={busy}
          onClick={() => void write(() => api.decide(run, "cancel"))}
        >
          {t("Cancelar", "Cancel")}
        </button>
      )}
    </section>
  );
}
export function Runs({ routines }: { routines: Routine[] }) {
  const { api } = useVault();
  const { t } = useLocale();
  const query = useQuery({
    queryKey: ["runs"],
    queryFn: api.runs,
    refetchInterval: 5000,
  });
  const [selected, setSelected] = useState("");
  const [pending, setPending] = useState(false);
  const rows =
    query.data?.filter(
      (r) =>
        (!pending || r.status === "waiting_for_approval") &&
        (!selected || r.routineId === selected),
    ) ?? [];
  return (
    <ListLayout
      filters={
        <>
          <select
            aria-label={t("Rotina", "Routine")}
            value={selected}
            onChange={(e) => setSelected(e.target.value)}
          >
            <option value="">{t("Todas as rotinas", "All routines")}</option>
            {routines.map((r) => (
              <option value={r.id} key={r.id}>
                {r.name}
              </option>
            ))}
          </select>
          <button aria-pressed={pending} onClick={() => setPending(!pending)}>
            {t("Aguardando aprovação", "Awaiting approval")}
          </button>
        </>
      }
    >
      <State
        pending={query.isPending}
        error={query.isError}
        retry={query.refetch}
      >
        {rows.map((run) => (
          <Execution
            key={run.id}
            run={run}
            name={routines.find((r) => r.id === run.routineId)?.name}
          />
        ))}
        {!rows.length && (
          <section>
            {t(
              "Nenhuma execução. Simule uma rotina ou altere os filtros.",
              "No runs. Simulate a routine or change the filters.",
            )}
          </section>
        )}
      </State>
    </ListLayout>
  );
}
