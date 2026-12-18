import { useState, useEffect, useLayoutEffect, useRef, lazy, Suspense } from "react";
import { useQuery } from "@tanstack/react-query";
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
import { taskItems } from "../domains/planning/items";
import { Navigation, screens } from "./navigation";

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
  return { lists, items, routines, runs };
}

export function Workspace({ googleResult }: { googleResult: GoogleResult }) {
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
  const { lists, items, routines, runs } = useWorkspaceData();

  const focusOnNavigation = useRef(false);

  function go(target: Page, planningTarget: PlanningTarget = {}) {
    const { period, calendarDay, upcoming } = planningTarget;
    if (target !== "questions" && questionFilter.tag) {
      setQuestionFilter({ tag: "", search: "", revision: 0 });
    }
    focusOnNavigation.current = true;
    setFeedback(null);
    visit(
      target,
      period ? [period] : calendarDay ? ["day", calendarDay] : upcoming ? ["upcoming"] : [],
    );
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

  const failure =
    runs.data?.filter((run) => ["failed", "outcome_unknown"].includes(run.status)).length ?? 0;
  const hasAlerts = failure > 0 || runs.isError;
  const alerts = (
    <div className="actions">
      {failure > 0 && (
        <button onClick={() => go("runs")}>Review failures or uncertain results · {failure}</button>
      )}
      {runs.isError && <button onClick={() => go("runs")}>Check runs</button>}
      {!hasAlerts && <p>No notifications.</p>}
    </div>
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
            {page === "today" ? (
              <Today
                routineError={runs.isError || routines.isError}
                {...planning}
                go={go}
                routines={routines.data ?? []}
                runs={runs.data ?? []}
              />
            ) : (
              <TaskContent connect={planning.connect}>
                <Catalog key={page} {...planning} page={page} />
              </TaskContent>
            )}
          </>
        );
    }
  }

  return (
    <div className="shell">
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
      <Navigation page={page} go={go} open={showModal} alert={hasAlerts} />
      <main id="main" tabIndex={-1} ref={main} className="workspace">
        <PageHeader
          title={screens[page].title}
          detail={page === "today" ? date(today, true) + " · " + zone : screens[page].detail}
        >
          {page === "settings" && <ThemePicker />}
          {page === "today" && <TodayActions {...planning} />}
        </PageHeader>
        {page === "today" && hasAlerts && <div className="notice mb-5">{alerts}</div>}
        <Suspense fallback={<p role="status">Loading…</p>}>{content()}</Suspense>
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
            planning={planning}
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
