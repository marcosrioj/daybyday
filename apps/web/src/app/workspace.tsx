import {
  Activity as PreservedView,
  useState,
  useEffect,
  useLayoutEffect,
  useRef,
  lazy,
  Suspense,
} from "react";
import { useIsFetching } from "@tanstack/react-query";
import { ArrowRight, CalendarDays } from "lucide-react";
import { Temporal } from "@js-temporal/polyfill";
import { Toaster } from "sonner";
import { useLocale, usePreferences } from "../providers/preferences";
import type { Page } from "../shared/constants/app";
import type { GoogleResult } from "../platform/google";
import type { Entry } from "../shared/types/contracts";
import { Dialog } from "../shared/ui/controls";
import { ThemePicker } from "../shared/ui/theme-picker";
import { PageHeader } from "../shared/layout/page-layouts";

import { TagFilter } from "../domains/questions/tag-filter";
import { knowledgeRoute, legacyQuestion } from "../domains/questions/knowledge-route";
import { RecordTrail } from "../domains/planning/record-trail";
import { recordDestination, recordRoute } from "../domains/planning/record-route";
import { editorPath, planningRoute } from "../domains/planning/planning-route";
import { canLeaveDraft, parseRoute, useRoute, visit } from "../shared/lib/route";
import type { PlanningTarget } from "../domains/planning/outlook";
import { Today, TodayActions } from "../domains/planning/today";

import { useTasks, TaskContent } from "../domains/planning/google-tasks";
import { OriginalTasks, useTaskOutlook } from "../domains/planning/task-schedules";
import { isOverdue, taskItems } from "../domains/planning/items";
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

const Catalog = lazy(() =>
  import("../domains/planning/catalog").then((module) => ({ default: module.Catalog })),
);
const CalendarView = lazy(() =>
  import("../domains/planning/calendar-view").then((module) => ({ default: module.CalendarView })),
);
const TaskOccurrences = lazy(() => import("../domains/planning/task-occurrences"));
const WorkspaceSearch = lazy(() => import("./workspace-search"));
const RecordDetails = lazy(() => import("../domains/planning/record-details"));
const Editor = lazy(() =>
  import("../domains/planning/routed-editor").then((mod) => ({ default: mod.RoutedEditor })),
);
const Settings = lazy(() =>
  import("../domains/settings/settings").then((mod) => ({ default: mod.Settings })),
);

const Questions = lazy(() =>
  import("../domains/questions/questions").then((mod) => ({ default: mod.QuestionsPage })),
);

const Tags = lazy(() => import("../domains/questions/tag-list"));
const KnowledgeDetails = lazy(() => import("../domains/questions/knowledge-details"));

const Activity = lazy(() =>
  import("../domains/activity/activity").then((mod) => ({ default: mod.ActivityPage })),
);

function useWorkspaceData() {
  const query = useTasks();
  const tasks = query.isSuccess && query.data.connected ? query.data : null;
  const items = tasks ? taskItems(tasks) : [];
  const lists = tasks?.lists ?? [];
  return { lists, items, tasksPending: query.isPending, tasksError: query.isError };
}

export function Workspace({ googleResult }: { googleResult: GoogleResult }) {
  useLayoutEffect(() => {
    if (googleResult) visit("settings", ["google"], true);
  }, [googleResult]);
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
  const { theme } = usePreferences();
  const { page, path, navigate } = useRoute();
  const { base, editor } = planningRoute(page, path);
  const planningRecord = recordRoute(page, path);
  const knowledge = knowledgeRoute(page, path);
  const record = planningRecord ?? knowledge;
  // Accept saved links from the previous editor without opening a second view.
  useLayoutEffect(() => {
    const legacy = page === "questions" && legacyQuestion(path);
    if (legacy) visit(page, legacy, true);
    if (editor?.action !== "edit" || !editor.id || !editor.group) return;
    const ref =
      editor.kind === "task"
        ? { kind: "task" as const, id: editor.id, listId: editor.group }
        : { kind: "event" as const, id: editor.id };
    const destination = recordDestination(page, base, ref);
    visit(destination.page, [...destination.path, "edit"], true);
  }, [base, editor, page, path]);
  const editing = record?.tail[0] === "edit";
  const detailTitle = record
    ? record.ref.kind[0].toUpperCase() + record.ref.kind.slice(1) + " details"
    : screens[page].title;
  const heading = editing ? "Edit " + record.ref.kind : detailTitle;
  const returnPoint = useRef<{ link: HTMLElement; area: number; document: number } | null>(null);
  const snapshot = useRef<{ key: string; item: Entry } | null>(null);
  const modal = path.at(-2) === "overlay" ? path.at(-1) : null;
  const closeModal = () => navigate(path.slice(0, -2), true);
  const showModal = (name: string) => navigate([...path, "overlay", name]);
  useLayoutEffect(() => {
    if (!editor || editor.key !== snapshot.current?.key) snapshot.current = null;
  }, [editor]);
  const [feedback, setFeedback] = useState<GoogleResult>(googleResult);
  const [questionFilter, setQuestionFilter] = useState({ tag: "", search: "", revision: 0 });
  const [taskRevision, setTaskRevision] = useState(0);
  const [, tick] = useState(0);
  const main = useRef<HTMLElement>(null);
  const today = Temporal.Now.plainDateISO(zone).toString();
  const { lists, items, tasksPending, tasksError } = useWorkspaceData();
  const taskView = page === "today" || page === "tasks" || page === "inbox";
  const outlook = useTaskOutlook(
    items,
    today,
    lists.length > 0 && (taskView || modal === "search"),
  );

  const focusOnNavigation = useRef(false);

  function changePage(target: Page, next: string[]) {
    if (!canLeaveDraft()) return;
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
    // An alert always opens the entire overdue list, even from a filtered task page.
    if (page === "tasks" && target === "tasks" && period === "overdue")
      setTaskRevision((revision) => revision + 1);
    changePage(
      target,
      period ? [period] : calendarDay ? ["day", calendarDay] : upcoming ? ["upcoming"] : [],
    );
  }

  // Reset the scroll position for page navigation, preserving it for editors and overlays.
  const section = page === "calendar" ? JSON.stringify(base) : page === "settings" ? path[0] : "";
  const lastView = useRef<{
    page: Page;
    section: string;
    target?: string;
    editing: boolean;
  } | null>(null);
  useLayoutEffect(() => {
    const last = lastView.current;
    const target = record?.target;
    if (
      !focusOnNavigation.current &&
      page === last?.page &&
      section === last.section &&
      target === last.target &&
      editing === last.editing
    )
      return;
    document.title = heading + " | DayByDay";
    lastView.current = { page, section, target, editing };
    const point = returnPoint.current;
    const restore =
      !focusOnNavigation.current &&
      last?.target &&
      !target &&
      page === last.page &&
      section === last.section;
    focusOnNavigation.current = false;
    if (!target) returnPoint.current = null;
    if (restore && point) {
      main.current?.scrollTo(0, point.area);
      window.scrollTo(0, point.document);
      if (point.link.isConnected) point.link.focus({ preventScroll: true });
      else if (!document.querySelector("dialog[open]"))
        main.current?.focus({ preventScroll: true });
      return;
    }
    scrollToTop(main.current);
    if (last?.editing && target && last.target === target && !editing) {
      const editLink = main.current?.querySelector<HTMLElement>(".record-overview a.action-icon");
      if (editLink) {
        editLink.focus({ preventScroll: true });
        return;
      }
    }
    if (last || target) main.current?.focus({ preventScroll: true });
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

  const overdue = items.filter((item) => isOverdue(item, today)).length;
  const tools: Tools = {
    mobile: useMediaQuery("(max-width: 1279px)"),
    open: showModal,
    alert: overdue > 0 || tasksError,
    settings: (tab) => changePage("settings", [tab]),
  };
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
      if (!canLeaveDraft()) return;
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
      case "questions":
        return <Questions search={questionFilter.search} />;
      case "tags":
        return <Tags />;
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
                {...display}
                go={go}
              />
            ) : (
              <TaskContent connect={planning.connect}>
                <Catalog key={page + taskRevision} {...display} page={page} />
              </TaskContent>
            )}
          </>
        );
    }
  }

  return (
    <OriginalTasks value={items}>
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
          onClickCapture={(event) => {
            const link =
              event.target instanceof Element &&
              event.target.closest<HTMLElement>("a.record-link, a.record-title, a.action-icon");
            if (!record && link && !event.ctrlKey && !event.metaKey && !event.shiftKey)
              returnPoint.current = {
                link,
                area: event.currentTarget.scrollTop,
                document: window.scrollY,
              };
          }}
          onScroll={(event) => {
            const area = event.currentTarget;
            // Keep the gap wider than the toolbar’s height change so short pages stay still.
            if (area.scrollTop > 48) area.dataset.scrolled = "true";
            if (area.scrollTop <= 8) delete area.dataset.scrolled;
          }}
        >
          <LoadingBar />
          <PageHeader
            {...screens[page]}
            title={heading}
            trail={
              record && (
                <RecordTrail
                  page={page}
                  title={screens[page].title}
                  base={record.base}
                  parent={knowledge?.parent}
                  details={editing ? { label: detailTitle, path: record.root } : undefined}
                  today={today}
                />
              )
            }
            detail={
              editing
                ? knowledge
                  ? "Save changes or cancel to return to the previous view."
                  : "Save to Google or cancel to return to the previous view. Changes to a recurring event apply only to the selected date."
                : record
                  ? "Review this " +
                    record.ref.kind +
                    " and its local activity. Use the breadcrumb to return to your previous view."
                  : screens[page].detail
            }
          >
            <ToolbarActions {...tools} />
          </PageHeader>
          <TagFilter
            key={page === "questions" ? questionFilter.revision : "other"}
            initial={page === "questions" ? questionFilter.tag : ""}
          >
            <div className="workspace-content">
              <PreservedView mode={record ? "hidden" : "visible"}>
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
                <Suspense fallback={<p role="status">Loading…</p>}>{content()}</Suspense>
              </PreservedView>
              {record && (
                <Suspense fallback={<p role="status">Loading details…</p>}>
                  {planningRecord && (
                    <RecordDetails
                      key={planningRecord.target}
                      route={planningRecord}
                      {...planning}
                    />
                  )}
                  {knowledge && <KnowledgeDetails key={knowledge.target} route={knowledge} />}
                </Suspense>
              )}
            </div>
          </TagFilter>
        </main>
        {modal === "alerts" && (
          <Dialog title="Notifications" close={closeModal}>
            {tasksError ? (
              <div className="stack">
                <p role="alert">Google Tasks is unavailable.</p>
                <button onClick={() => go("tasks")}>
                  Open Tasks <ArrowRight aria-hidden />
                </button>
              </div>
            ) : overdue ? (
              <button onClick={() => go("tasks", { period: "overdue" })}>
                Review {overdue} overdue {overdue === 1 ? "task" : "tasks"}{" "}
                <ArrowRight aria-hidden />
              </button>
            ) : (
              <p>{tasksPending ? "Checking tasks…" : "No notifications."}</p>
            )}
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
                if (!canLeaveDraft()) return;
                setQuestionFilter({
                  tag,
                  search: search.slice(0, 100),
                  revision: questionFilter.revision + 1,
                });
                setFeedback(null);
                focusOnNavigation.current = true;
                visit("questions", [], true);
              }}
            />
          </Suspense>
        )}
        {editor && (editor.action === "new" || !editor.id || !editor.group) && (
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
      {/* Keep the previous save notice clear of the editor's sticky actions. */}
      <Toaster theme={theme} position={editing ? "top-right" : "bottom-right"} closeButton />
    </OriginalTasks>
  );
}
