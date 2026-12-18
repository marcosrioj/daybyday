import { useState, useEffect, useLayoutEffect, useRef, lazy, Suspense } from "react";
import { useIsFetching, useQuery } from "@tanstack/react-query";
import { ArrowRight, CalendarDays } from "lucide-react";
import { Temporal } from "@js-temporal/polyfill";
import { useSession } from "../providers/session";
import { useLocale } from "../providers/preferences";
import type { Page } from "../shared/constants/app";
import type { GoogleResult } from "../platform/google";
import type { Entry } from "../shared/types/contracts";
import { Dialog, State } from "../shared/ui/controls";
import { ThemePicker } from "../shared/ui/theme-picker";
import { PageHeader } from "../shared/layout/page-layouts";

import { editorPath, planningRoute } from "../domains/planning/planning-route";
import { parseRoute, useRoute, visit } from "../shared/lib/route";
import type { PlanningTarget } from "../domains/planning/outlook";
import { Today, TodayActions } from "../domains/planning/today";

import { useTasks, TaskContent } from "../domains/planning/google-tasks";
import { useTaskOutlook } from "../domains/planning/task-schedules";
import { taskItems } from "../domains/planning/items";
import { Navigation, screens } from "./navigation";
import { ToolbarActions, useMediaQuery, type Tools } from "./workspace-tools";

function sidebarPreference() {
  try {
    return localStorage.getItem("dbd.sidebarCompact") === "true";
  } catch {
    return false;
  }
}

function LoadingBar() {
  const fetching = useIsFetching();
  return fetching > 0 ? <div className="loading-bar" aria-hidden /> : null;
}

function scrollToTop(area: HTMLElement | null) {
  // The document scrolls on mobile. Desktop keeps the sidebar outside the scrolling workspace.
  window.scrollTo(0, 0);
  area?.scrollTo(0, 0);
}

const Templates = lazy(() =>
  import("../domains/automation/automation").then((module) => ({ default: module.Templates })),
);
const Runs = lazy(() =>
  import("../domains/automation/runs").then((module) => ({ default: module.Runs })),
);
const Catalog = lazy(() =>
  import("../domains/planning/catalog").then((module) => ({ default: module.Catalog })),
);
const CalendarView = lazy(() =>
  import("../domains/planning/calendar-view").then((module) => ({ default: module.CalendarView })),
);
const TaskOccurrences = lazy(() => import("../domains/planning/task-occurrences"));
const WorkspaceSearch = lazy(() => import("./workspace-search"));
const Editor = lazy(() =>
  import("../domains/planning/routed-editor").then((mod) => ({ default: mod.RoutedEditor })),
);
const Settings = lazy(() =>
  import("../domains/settings/settings").then((mod) => ({ default: mod.Settings })),
);

const Questions = lazy(() =>
  import("../domains/questions/questions").then((mod) => ({ default: mod.QuestionsPage })),
);

const Activity = lazy(() =>
  import("../domains/activity/activity").then((mod) => ({ default: mod.ActivityPage })),
);

function useWorkspaceData() {
  const { api } = useSession();
  const query = useTasks();
  const tasks = query.isSuccess && query.data.connected ? query.data : null;
  const items = tasks ? taskItems(tasks) : [];
  const lists = tasks?.lists ?? [];
  const routines = useQuery({ queryKey: ["routines"], queryFn: api.routines });
  const runs = useQuery({ queryKey: ["runs"], queryFn: api.runs });
  return { lists, items, routines, runs, tasksPending: query.isPending };
}

export function Workspace({ googleResult }: { googleResult: GoogleResult }) {
  const [compact, setCompact] = useState(sidebarPreference);
  function toggleSidebar() {
    setCompact(!compact);
    try {
      if (compact) localStorage.removeItem("dbd.sidebarCompact");
      else localStorage.setItem("dbd.sidebarCompact", "true");
    } catch {
      // Keep the choice for this tab if storage is disabled.
    }
  }
  const { zone, date } = useLocale();
  const { page, path, navigate } = useRoute();
  const { base, editor } = planningRoute(page, path);
  const snapshot = useRef<{ key: string; item: Entry } | null>(null);
  const modal = path.at(-2) === "overlay" ? path.at(-1) : null;
  const closeModal = () => navigate(path.slice(0, -2), true);
  const showModal = (name: string) => navigate([...path, "overlay", name]);
  useLayoutEffect(() => {
    if (!editor || editor.key !== snapshot.current?.key) snapshot.current = null;
  }, [editor]);
  const [feedback, setFeedback] = useState<GoogleResult>(googleResult);
  const [questionFilter, setQuestionFilter] = useState({ tag: "", search: "", revision: 0 });
  const [, tick] = useState(0);
  const main = useRef<HTMLElement>(null);
  const today = Temporal.Now.plainDateISO(zone).toString();
  const { lists, items, routines, runs, tasksPending } = useWorkspaceData();
  const taskView = page === "today" || page === "tasks" || page === "inbox";
  const outlook = useTaskOutlook(
    items,
    today,
    lists.length > 0 && (taskView || modal === "search"),
  );

  const focusOnNavigation = useRef(false);

  function changePage(target: Page, next: string[]) {
    if (target !== "questions" && questionFilter.tag) {
      setQuestionFilter({ tag: "", search: "", revision: 0 });
    }
    setFeedback(null);
    const previous = location.hash;
    focusOnNavigation.current = true;
    visit(target, next, !!modal);
    if (location.hash === previous) {
      focusOnNavigation.current = false;
      main.current?.focus({ preventScroll: true });
      scrollToTop(main.current);
    }
  }

  function go(target: Page, { period, calendarDay, upcoming }: PlanningTarget = {}) {
    changePage(
      target,
      period ? [period] : calendarDay ? ["day", calendarDay] : upcoming ? ["upcoming"] : [],
    );
  }

  // Reset the scroll position for page navigation, preserving it for editors and overlays.
  const section = page === "calendar" ? JSON.stringify(base) : page === "settings" ? path[0] : "";
  const lastView = useRef<{ page: Page; section: string } | null>(null);
  useLayoutEffect(() => {
    const last = lastView.current;
    if (page !== last?.page) document.title = screens[page].title + " | DayByDay";
    if (focusOnNavigation.current || page !== last?.page || section !== last.section) {
      scrollToTop(main.current);
      lastView.current = { page, section };
    }
    if (!focusOnNavigation.current) return;
    focusOnNavigation.current = false;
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
        const route = parseRoute(location.hash);
        visit(route.page, [...route.path, "overlay", "search"]);
      }
    };
    window.addEventListener("keydown", shortcuts);
    const clock = setInterval(() => tick((n) => n + 1), 30000);
    return () => {
      clearInterval(clock);
      window.removeEventListener("keydown", shortcuts);
    };
  }, []);

  const failed = runs.data?.filter((run) => run.status === "failed").length ?? 0;
  const uncertain = runs.data?.filter((run) => run.status === "outcome_unknown").length ?? 0;
  const hasAlerts = failed + uncertain > 0 || runs.isError;
  const tools: Tools = {
    mobile: useMediaQuery("(max-width: 1279px)"),
    open: showModal,
    alert: hasAlerts,
    settings: (tab) => changePage("settings", [tab]),
  };
  const alerts = hasAlerts ? (
    <section className="run-notice" aria-label="Runs requiring attention">
      <div>
        <div className="actions">
          {runs.isError ? (
            <span className="badge amber">Run history unavailable</span>
          ) : (
            <>
              {failed > 0 && <span className="badge red">Failed · {failed}</span>}
              {uncertain > 0 && <span className="badge amber">Uncertain · {uncertain}</span>}
            </>
          )}
        </div>
        <p>
          {runs.isError
            ? "Open Runs to refresh the latest results."
            : "Check the latest results before running these routines again."}
        </p>
      </div>
      <button onClick={() => changePage("runs", runs.isError ? [] : ["failures"])}>
        {runs.isError ? "Check runs" : "Review runs"} <ArrowRight aria-hidden />
      </button>
    </section>
  ) : (
    <p>{runs.isPending ? "Checking routine runs…" : "No notifications."}</p>
  );

  const planning = {
    connect: () => go("settings"),
    lists,
    items,
    today,
    open: (item: Entry | null) => {
      if (!item) {
        if (editor) navigate(base, true);
        return;
      }
      const route = editorPath(page, base, item, zone);
      const next = planningRoute(route.destination, route.path).editor!;
      snapshot.current = { key: next.key, item };
      visit(route.destination, route.path, !!modal);
    },
  };
  const display = { ...planning, items: outlook.items };
  function content() {
    switch (page) {
      case "calendar":
        return <CalendarView {...planning} />;
      case "routines":
        return (
          <State pending={routines.isPending} error={routines.isError} retry={routines.refetch}>
            <Templates routines={routines.data ?? []} onRun={() => go("runs")} />
          </State>
        );
      case "runs":
        return <Runs routines={routines.data ?? []} />;
      case "questions":
        return (
          <Questions
            key={questionFilter.revision}
            tag={questionFilter.tag}
            search={questionFilter.search}
          />
        );
      case "activity":
        return <Activity />;
      case "settings":
        return <Settings feedback={feedback} dismiss={() => setFeedback(null)} />;
      default:
        return (
          <>
            {outlook.checking && <p role="status">Checking task schedules…</p>}
            {outlook.unavailable && (
              <div role="alert" className="actions notice">
                Task schedules are unavailable. Only regular Google Tasks are shown.
                <button disabled={outlook.fetching} onClick={() => void outlook.retry()}>
                  Retry schedules
                </button>
              </div>
            )}
            {page === "today" ? (
              <Today
                tasksPending={tasksPending}
                checkingSchedules={outlook.checking}
                routineError={runs.isError || routines.isError}
                {...display}
                go={go}
                routines={routines.data ?? []}
                runs={runs.data ?? []}
              />
            ) : (
              <TaskContent connect={planning.connect}>
                <Catalog key={page} {...display} page={page} />
              </TaskContent>
            )}
          </>
        );
    }
  }

  return (
    <div className="shell" data-compact={compact}>
      <a
        className="skip"
        href="#main"
        onClick={(event) => {
          event.preventDefault();
          main.current?.focus();
        }}
      >
        Skip to content
      </a>
      <Navigation page={page} go={go} {...tools} compact={compact} toggle={toggleSidebar} />
      <main
        id="main"
        tabIndex={-1}
        ref={main}
        className="workspace"
        onScroll={(event) => {
          const area = event.currentTarget;
          if (area.scrollTop > 32) area.dataset.scrolled = "true";
          if (area.scrollTop <= 8) delete area.dataset.scrolled;
        }}
      >
        <LoadingBar />
        <PageHeader {...screens[page]}>
          <ToolbarActions {...tools} />
        </PageHeader>
        <div className="workspace-content">
          {page === "settings" && (
            <div className="appearance">
              <ThemePicker />
            </div>
          )}
          {page === "today" && (
            <div className="day-toolbar">
              <p>
                <CalendarDays aria-hidden /> <time dateTime={today}>{date(today, true)}</time>{" "}
                <span>{zone}</span>
              </p>
              <div className="actions">
                <TodayActions {...planning} />
              </div>
            </div>
          )}
          {page === "today" && hasAlerts && alerts}
          <Suspense fallback={<p role="status">Loading…</p>}>{content()}</Suspense>
        </div>
      </main>
      {modal === "alerts" && (
        <Dialog title="Notifications" close={closeModal}>
          {alerts}
        </Dialog>
      )}
      {modal === "schedules" && (
        <Dialog title="Task schedules and repeats" close={closeModal}>
          <Suspense fallback={<p role="status">Loading…</p>}>
            <TaskOccurrences today={today} items={items} connect={planning.connect} />
          </Suspense>
        </Dialog>
      )}
      {modal === "search" && (
        <Suspense fallback={null}>
          <WorkspaceSearch
            go={go}
            planning={display}
            close={closeModal}
            showQuestions={(tag, search) => {
              setQuestionFilter({
                tag,
                search: search.slice(0, 100),
                revision: questionFilter.revision + 1,
              });
              go("questions");
            }}
          />
        </Suspense>
      )}
      {editor && (
        <Suspense fallback={<p role="status">Loading…</p>}>
          <Editor
            {...planning}
            key={editor.key}
            route={editor}
            snapshot={snapshot.current?.key === editor.key ? snapshot.current.item : undefined}
          />
        </Suspense>
      )}
    </div>
  );
}
