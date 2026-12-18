import { useState, useEffect, useRef, lazy, Suspense } from "react";
import { useInfiniteQuery, useQuery } from "@tanstack/react-query";
import {
  CalendarDays,
  Inbox,
  ListChecks,
  Notebook,
  Settings2,
  Sun,
  Workflow,
  History,
  ShieldCheck,
} from "lucide-react";
import { Temporal } from "@js-temporal/polyfill";
import { useVault } from "../providers/vault";
import { useLocale } from "../providers/preferences";
import { pages, type Page } from "../shared/constants/app";
import type { Item } from "../shared/types/contracts";
import { Dialog, Mark, State } from "../shared/ui/controls";
import { PageHeader } from "../shared/layout/page-layouts";
import { Agenda, Catalog, SearchPanel, Today } from "../domains/planning/views";

import { Templates, Runs } from "../domains/automation/automation";

const Editor = lazy(() =>
  import("../domains/planning/editor").then((mod) => ({ default: mod.Editor })),
);
const Settings = lazy(() =>
  import("../domains/settings/settings").then((mod) => ({
    default: mod.Settings,
  })),
);
const icons = {
  today: Sun,
  inbox: Inbox,
  tasks: ListChecks,
  notes: Notebook,
  calendar: CalendarDays,
  routines: Workflow,
  runs: History,
  settings: Settings2,
};
export function Workspace() {
  const { api } = useVault();
  const { t, zone } = useLocale();
  const [page, setPage] = useState<Page>("today");
  const [showBackup, setBackup] = useState(false);
  const [modal, setModal] = useState<"search" | "menu" | "alerts" | null>(null);
  const [editor, setEditor] = useState<Item | null>(null);
  const [, tick] = useState(0);
  const main = useRef<HTMLElement>(null);
  const today = Temporal.Now.plainDateISO(zone).toString();
  const labels: Record<Page, string> = {
    today: t("Hoje", "Today"),
    inbox: t("Caixa de entrada", "Inbox"),
    tasks: t("Tarefas", "Tasks"),
    notes: t("Notas", "Notes"),
    calendar: t("Agenda", "Calendar"),
    routines: t("Rotinas", "Routines"),
    runs: t("Execuções", "Runs"),
    settings: t("Configurações", "Settings"),
  };
  const query = useInfiniteQuery({
    queryKey: ["items"],
    initialPageParam: 0,
    queryFn: ({ pageParam, signal }) => api.items(pageParam, signal),
    getNextPageParam: (last, _, n) =>
      last.length === 200 ? n + 200 : undefined,
  });
  const items = [
    ...new Map((query.data?.pages.flat() ?? []).map((i) => [i.id, i])).values(),
  ];
  const lists = [...new Set(items.map((i) => i.listName).filter(Boolean))];
  const routines = useQuery({ queryKey: ["routines"], queryFn: api.routines });
  const runs = useQuery({ queryKey: ["runs"], queryFn: api.runs });
  const backup = useQuery({ queryKey: ["backups"], queryFn: api.backups });
  const latest = backup.data?.items[0];
  const approval =
    runs.data?.filter((r) => r.status === "waiting_for_approval").length ?? 0;
  const failure =
    runs.data?.filter((r) => ["failed", "outcome_unknown"].includes(r.status))
      .length ?? 0;
  function go(target: Page, backup = false) {
    setPage(target);
    setBackup(backup);
    setModal(null);
    setEditor(null);
    window.scrollTo(0, 0);
    requestAnimationFrame(() => main.current?.focus());
  }
  useEffect(() => {
    const shortcuts = (e: KeyboardEvent) => {
      if (
        (e.ctrlKey || e.metaKey) &&
        e.key.toLowerCase() === "k" &&
        !document.querySelector("dialog[open]")
      ) {
        e.preventDefault();
        setModal("search");
      }
    };
    window.addEventListener("keydown", shortcuts);
    const clock = setInterval(() => tick((n) => n + 1), 30000);
    return () => {
      clearInterval(clock);
      window.removeEventListener("keydown", shortcuts);
    };
  }, []);
  const nav = (
    <nav className="nav">
      <Mark />
      {pages.map((p) => {
        const Icon = icons[p];
        return (
          <button
            key={p}
            aria-current={page === p ? "page" : undefined}
            onClick={() => go(p)}
          >
            <Icon />
            {labels[p]}
          </button>
        );
      })}
      <span className="privacy">
        <ShieldCheck />
        {t("Cofre local", "Local vault")}
      </span>
    </nav>
  );
  const alert =
    !!approval ||
    !!failure ||
    latest?.status === "failed" ||
    backup.isError ||
    runs.isError;
  const alerts = (
    <div className="stack">
      {approval > 0 && (
        <button onClick={() => go("runs")}>
          {t("Aguardando aprovação", "Awaiting approval")} · {approval}
        </button>
      )}
      {failure > 0 && (
        <button onClick={() => go("runs")}>
          {t(
            "Revisar falhas ou resultados incertos",
            "Review failures or uncertain results",
          )}{" "}
          · {failure}
        </button>
      )}
      {(backup.isError || latest?.status === "failed") && (
        <button onClick={() => go("settings", true)}>
          {t("Verificar falha de backup", "Review backup failure")}
        </button>
      )}
      {runs.isError && (
        <button onClick={() => go("runs")}>
          {t("Verificar execuções", "Check runs")}
        </button>
      )}
      {!alert && <p>{t("Sem notificações.", "No notifications.")}</p>}
    </div>
  );
  const planning = {
    items,
    today,
    open: (item: Item) => {
      setModal(null);
      setEditor(item);
    },
  };
  const more = query.hasNextPage && (
    <button
      disabled={query.isFetching}
      onClick={() => void query.fetchNextPage()}
    >
      {t(
        "Carregar mais itens para incluir na busca e na agenda",
        "Load more for search and calendar",
      )}
    </button>
  );
  return (
    <div className="shell">
      <a className="skip" href="#main">
        {t("Pular para o conteúdo", "Skip to content")}
      </a>
      <aside className="rail">{nav}</aside>
      <div className="min-w-0">
        <PageHeader title={labels[page]} open={setModal} alert={alert} />
        <main id="main" tabIndex={-1} ref={main} className="workspace">
          {page === "today" && alert && <div className="mb-4">{alerts}</div>}
          {page === "today" &&
            backup.data &&
            !items.length &&
            !query.isPending && (
              <button className="mb-4" onClick={() => go("settings", true)}>
                {t("Conferir pasta de backups", "Check backup folder")}
              </button>
            )}
          <Suspense fallback={<State pending error={false} retry={() => {}} />}>
            {page === "routines" ? (
              <State
                pending={routines.isPending}
                error={routines.isError}
                retry={routines.refetch}
              >
                <Templates
                  routines={routines.data ?? []}
                  onRun={() => go("runs")}
                />
              </State>
            ) : page === "runs" ? (
              <Runs routines={routines.data ?? []} />
            ) : page === "settings" ? (
              <Settings key={String(showBackup)} backup={showBackup} />
            ) : (
              <State
                pending={query.isPending}
                error={query.isError}
                retry={query.refetch}
              >
                {more && <div className="mb-4">{more}</div>}
                {page === "today" ? (
                  <Today
                    {...planning}
                    go={go}
                    routines={routines.data ?? []}
                    runs={runs.data ?? []}
                  />
                ) : page === "calendar" ? (
                  <Agenda {...planning} />
                ) : (
                  <Catalog key={page} {...planning} page={page} />
                )}
              </State>
            )}
          </Suspense>
        </main>
      </div>
      {modal && (
        <Dialog
          drawer={modal === "menu"}
          title={
            modal === "menu"
              ? t("Menu", "Menu")
              : modal === "search"
                ? t("Buscar", "Search")
                : t("Notificações", "Notifications")
          }
          close={() => setModal(null)}
        >
          {modal === "menu" ? (
            nav
          ) : modal === "alerts" ? (
            alerts
          ) : (
            <>
              <SearchPanel {...planning} />
              {more}
            </>
          )}
        </Dialog>
      )}
      {editor && (
        <Suspense fallback={<State pending error={false} retry={() => {}} />}>
          <Editor
            key={editor.id}
            item={editor}
            today={today}
            lists={lists}
            open={setEditor}
          />
        </Suspense>
      )}
    </div>
  );
}
