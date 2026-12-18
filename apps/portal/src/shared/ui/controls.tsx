import {
  useId,
  useRef,
  useLayoutEffect,
  useState,
  type PropsWithChildren,
  type ButtonHTMLAttributes,
  type ReactNode,
} from "react";
import { X, Languages, LockKeyhole, RefreshCw } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useVault } from "../../providers/vault";
import { zones } from "../constants/app";
export function Mark() {
  return (
    <span className="mark">
      <img src="/day.svg" alt="" width="40" height="40" />
      DayByDay
    </span>
  );
}
export function IconButton({
  label,
  ...rest
}: ButtonHTMLAttributes<HTMLButtonElement> & { label: string }) {
  return (
    <button
      type="button"
      className="icon"
      title={label}
      aria-label={label}
      {...rest}
    />
  );
}
export function Language() {
  const { t, locale, setLocale } = useLocale();
  return (
    <IconButton
      label={t("Usar inglês canadense", "Usar português brasileiro")}
      onClick={() => setLocale(locale === "en-CA" ? "pt-BR" : "en-CA")}
    >
      <Languages />
    </IconButton>
  );
}
export function ZonePicker({
  zone,
  onChange,
}: {
  zone: string;
  onChange: (zone: string) => void;
}) {
  const { t } = useLocale();
  return (
    <label>
      {t("Fuso horário", "Time zone")}
      <select value={zone} onChange={(e) => onChange(e.target.value)}>
        {zones.map((z) => (
          <option key={z}>{z}</option>
        ))}
      </select>
    </label>
  );
}
export function Lock() {
  const { lock } = useVault();
  const { t } = useLocale();
  return (
    <IconButton label={t("Bloquear", "Lock")} onClick={lock}>
      <LockKeyhole />
    </IconButton>
  );
}
export function Dialog({
  title,
  close,
  children,
  drawer = false,
}: PropsWithChildren<{ title: string; close: () => void; drawer?: boolean }>) {
  const ref = useRef<HTMLDialogElement>(null);
  const id = useId();
  const { t } = useLocale();
  useLayoutEffect(() => {
    const el = ref.current!;
    const previous = document.activeElement;
    el.showModal();
    el.querySelector<HTMLElement>("[data-focus]")?.focus();
    return () => {
      el.close();
      if (previous instanceof HTMLElement && previous.isConnected)
        previous.focus({ preventScroll: true });
    };
  }, []);
  return (
    <dialog
      ref={ref}
      aria-labelledby={id}
      className={drawer ? "drawer" : ""}
      onCancel={(e) => {
        e.preventDefault();
        close();
      }}
    >
      <div className="bar">
        <h2 id={id}>{title}</h2>
        <div className="actions">
          <Lock />
          <IconButton label={t("Fechar", "Close")} onClick={close}>
            <X />
          </IconButton>
        </div>
      </div>
      {children}
    </dialog>
  );
}
export function ConfirmAction({
  title,
  description,
  commit,
  busy,
}: {
  title: string;
  description: ReactNode;
  commit: () => void;
  busy: boolean;
}) {
  const [open, setOpen] = useState(false);
  const { t } = useLocale();
  return (
    <>
      <button
        className="primary"
        type="button"
        disabled={busy}
        onClick={() => setOpen(true)}
      >
        {title}
      </button>
      {open && (
        <Dialog title={title} close={() => setOpen(false)}>
          {description}
          <div className="actions mt-5">
            <button onClick={() => setOpen(false)}>
              {t("Voltar", "Back")}
            </button>
            <button
              className="primary"
              onClick={() => {
                setOpen(false);
                commit();
              }}
            >
              {t("Confirmar", "Confirm")}
            </button>
          </div>
        </Dialog>
      )}
    </>
  );
}
export function ContextHint({ children }: PropsWithChildren) {
  return <p className="hint">{children}</p>;
}
export function State({
  pending,
  error,
  retry,
  children,
}: PropsWithChildren<{
  pending: boolean;
  error: boolean;
  retry: () => unknown;
}>) {
  const { t } = useLocale();
  if (error)
    return (
      <div role="alert" className="row">
        {t("Não foi possível atualizar.", "Could not refresh.")}
        <button onClick={retry}>
          <RefreshCw />
          {t("Tentar novamente", "Retry")}
        </button>
      </div>
    );
  if (pending)
    return (
      <div className="skeleton" role="status">
        {t("Carregando…", "Loading…")}
      </div>
    );
  return children;
}
export function Status({ status }: { status: string }) {
  const { t } = useLocale();
  const statuses: Record<string, string> = {
    queued: t("Na fila", "Queued"),
    running: t("Em execução", "Running"),
    completed: t("Concluída", "Completed"),
    failed: t("Falhou", "Failed"),
    waiting_for_unlock: t("Aguardando desbloqueio", "Waiting for unlock"),
    waiting_for_approval: t("Aguardando aprovação", "Waiting for approval"),
    cancelled: t("Cancelada", "Cancelled"),
    rejected: t("Rejeitada", "Rejected"),
    outcome_unknown: t("Resultado incerto", "Outcome uncertain"),
    blocked: t("Bloqueada", "Blocked"),
  };
  return (
    <strong className={status === "failed" ? "danger" : "accent"}>
      {Object.hasOwn(statuses, status)
        ? statuses[status]
        : t("Desconhecido", "Unknown")}
    </strong>
  );
}
