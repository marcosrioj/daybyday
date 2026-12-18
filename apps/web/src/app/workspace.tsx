import { useState, useEffect, useLayoutEffect, useRef, lazy, Suspense } from "react";
import { useInfiniteQuery, useQuery } from "@tanstack/react-query";
import { Temporal } from "@js-temporal/polyfill";
import { useVault } from "../providers/vault";
import { useLocale } from "../providers/preferences";
import type { Page } from "../shared/constants/app";
import type { Item } from "../shared/types/contracts";
import { Dialog, State } from "../shared/ui/controls";
import { ThemePicker } from "../shared/ui/theme-picker";
import { PageHeader } from "../shared/layout/page-layouts";
import { CalendarView, Catalog, SearchPanel } from "../domains/planning/views";
import { Today, TodayActions } from "../domains/planning/today";
import { Templates, Runs } from "../domains/automation/automation";
import { Navigation, screens } from "./navigation";

const Editor = lazy(() =>
  import("../domains/planning/editor").then((mod) => ({ default: mod.Editor })),
);
const Settings = lazy(() =>
  import("../domains/settings/settings").then((mod) => ({ default: mod.Settings })),
);

function useWorkspaceData() {
  const { api } = useVault();
  const query = useInfiniteQuery({
    queryKey: ["items"],
    initialPageParam: 0,
    queryFn: ({ pageParam, signal }) => api.items(pageParam, signal),
    getNextPageParam: (last, _, offset) => (last.length === 200 ? offset + 200 : undefined),
  });
  const items = [
    ...new Map((query.data?.pages.flat() ?? []).map((item) => [item.id, item])).values(),
  ];
  const routines = useQuery({ queryKey: ["routines"], queryFn: api.routines });
  const runs = useQuery({ queryKey: ["runs"], queryFn: api.runs });
  const backup = useQuery({ queryKey: ["backups"], queryFn: api.backups });
  return { query, items, routines, runs, backup };
}

export function Workspace() {
  const { zone, date } = useLocale();
  const [page, setPage] = useState<Page>("today");
  const [showBackup, setBackup] = useState(false);
  const [modal, setModal] = useState<"search" | "alerts" | null>(null);
  const [editor, setEditor] = useState<Item | null>(null);
  const [, tick] = useState(0);
  const main = useRef<HTMLElement>(null);
  const today = Temporal.Now.plainDateISO(zone).toString();
  const { query, items, routines, runs, backup } = useWorkspaceData();

  const focusOnNavigation = useRef(false);

  function go(target: Page, backup = false) {
    focusOnNavigation.current = true;
    setPage(target);
    setBackup(backup);
    setModal(null);
    setEditor(null);
  }

  // Move focus during the navigation commit, before the next keyboard action.
  useLayoutEffect(() => {
    if (!focusOnNavigation.current) return;
    focusOnNavigation.current = false;
    window.scrollTo(0, 0);
    main.current?.focus({ preventScroll: true });
  });

  useEffect(() => {
    const shortcuts = (event: KeyboardEvent) => {
      if (
        (event.ctrlKey || event.metaKey) &&
        event.key.toLowerCase() === "k" &&
        !document.querySelector("dialog[open]")
      ) {
        event.preventDefault();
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

  const approval = runs.data?.filter((run) => run.status === "waiting_for_approval").length ?? 0;
  const failure =
    runs.data?.filter((run) => ["failed", "outcome_unknown"].includes(run.status)).length ?? 0;
  const backupError = backup.isError || backup.data?.items[0]?.status === "failed";
  const hasAlerts = approval > 0 || failure > 0 || backupError || runs.isError;
  const alerts = (
    <div className="actions">
      {approval > 0 && <button onClick={() => go("runs")}>Awaiting approval · {approval}</button>}
      {failure > 0 && (
        <button onClick={() => go("runs")}>Review failures or uncertain results · {failure}</button>
      )}
      {backupError && <button onClick={() => go("settings", true)}>Review backup failure</button>}
      {runs.isError && <button onClick={() => go("runs")}>Check runs</button>}
      {!hasAlerts && <p>No notifications.</p>}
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
    <button disabled={query.isFetching} onClick={() => void query.fetchNextPage()}>
      Load more for search and calendar
    </button>
  );

  function content() {
    switch (page) {
      case "routines":
        return (
          <State pending={routines.isPending} error={routines.isError} retry={routines.refetch}>
            <Templates routines={routines.data ?? []} onRun={() => go("runs")} />
          </State>
        );
      case "runs":
        return <Runs routines={routines.data ?? []} />;
      case "settings":
        return <Settings key={String(showBackup)} backup={showBackup} />;
      default:
        return (
          <State pending={query.isPending} error={query.isError} retry={query.refetch}>
            {page === "today" ? (
              <Today
                {...planning}
                go={go}
                routines={routines.data ?? []}
                runs={runs.data ?? []}
                backupAvailable={!!backup.data}
              />
            ) : page === "calendar" ? (
              <CalendarView {...planning} />
            ) : (
              <Catalog key={page} {...planning} page={page} />
            )}
            {more && <div className="pager">{more}</div>}
          </State>
        );
    }
  }

  return (
    <div className="shell">
      <a className="skip" href="#main">
        Skip to content
      </a>
      <Navigation page={page} go={go} open={setModal} alert={hasAlerts} />
      <main id="main" tabIndex={-1} ref={main} className="workspace">
        <PageHeader
          title={screens[page].title}
          detail={page === "today" ? date(today, true) + " · " + zone : screens[page].detail}
        >
          {page === "settings" && <ThemePicker />}
          {page === "today" && query.isSuccess && <TodayActions {...planning} />}
        </PageHeader>
        {page === "today" && hasAlerts && <div className="notice mb-5">{alerts}</div>}
        <Suspense fallback={<p role="status">Loading…</p>}>{content()}</Suspense>
      </main>
      {modal && (
        <Dialog
          title={modal === "search" ? "Search" : "Notifications"}
          close={() => setModal(null)}
        >
          {modal === "alerts" ? (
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
        <Suspense fallback={<p role="status">Loading…</p>}>
          <Editor
            key={editor.id}
            item={editor}
            today={today}
            lists={[...new Set(items.map((item) => item.listName).filter(Boolean))]}
            open={setEditor}
          />
        </Suspense>
      )}
    </div>
  );
}
