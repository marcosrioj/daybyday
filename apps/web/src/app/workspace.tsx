import {
  Activity as PreservedView,
  useState,
  useEffect,
  useLayoutEffect,
  useMemo,
  useRef,
  lazy,
  Suspense,
} from "react";
import { useIsFetching } from "@tanstack/react-query";
import { CalendarDays } from "lucide-react";
import { Temporal } from "@js-temporal/polyfill";
import { Toaster } from "sonner";
import { useLocale, usePreferences } from "../providers/preferences";
import { useSession } from "../providers/session";
import type { Page } from "../shared/constants/app";
import type { ConsentOutcome } from "../platform/providers";
import type { Entry } from "../shared/types/contracts";
import { Dialog } from "../shared/ui/controls";
import { PageHeader } from "../shared/layout/page-layouts";

import { TagFilter } from "../domains/questions/tag-filter";
import { memoryRoute, legacyQuestion } from "../domains/questions/memory-route";
import { RecordTrail } from "../domains/planning/record-trail";
import { recordDestination, recordRoute } from "../domains/planning/record-route";
import { calendarSection, editorPath, planningRoute } from "../domains/planning/planning-route";
import { canLeaveDraft, parseRoute, useRoute, visit } from "../shared/lib/route";
import type { PlanningTarget } from "../domains/planning/outlook";
import { Today, TodayActions } from "../domains/planning/today";
import { QuickAccess } from "./quick-access";
import type { QuestionTarget } from "../domains/questions/question-board";

import { useTasks } from "../domains/planning/tasks";
import { OriginalTasks, useTaskOutlook } from "../domains/planning/task-schedules";
import { taskItems } from "../domains/planning/items";
import { TaskListsDialogContent } from "../domains/planning/task-lists";
import { useTaskReminders } from "../domains/planning/use-task-reminders";
import { NotificationDialog, useNotifications } from "../domains/messages/notifications";
import { EncryptionAlert } from "../domains/settings/encryption-notice";
import { messageSections } from "../domains/settings/settings-route";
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

const MemoryDetails = lazy(() => import("../domains/questions/memory-details"));

const Activity = lazy(() =>
  import("../domains/activity/activity").then((mod) => ({ default: mod.ActivityPage })),
);

const Messages = lazy(() =>
  import("../domains/messages/messages").then((mod) => ({ default: mod.MessagesPage })),
);

const Admin = lazy(() =>
  import("../domains/admin/admin").then((mod) => ({ default: mod.AdminPage })),
);

function useWorkspaceData() {
  const query = useTasks();
  const tasks = query.isSuccess ? query.data : null;
  const items = useMemo(() => (tasks ? taskItems(tasks) : []), [tasks]);
  // A new installation has no list yet. The first task creates one named My Tasks.
  const lists = tasks
    ? tasks.lists.length
      ? tasks.lists
      : [{ id: "@default", title: "My Tasks" }]
    : [];
  return { lists, items, tasksPending: query.isPending };
}

export function Workspace({ outcome }: { outcome: ConsentOutcome | null }) {
  useLayoutEffect(() => {
    if (outcome?.kind === "integration") visit("settings", ["integrations"], true);
  }, [outcome]);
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
  const { session } = useSession();
  const admin = session.role === "admin";
  // Anyone else who opens a link to Admin lands on Today.
  useLayoutEffect(() => {
    if (page === "admin" && !admin) visit("today", [], true);
  }, [page, admin]);
  const { base, editor } = planningRoute(page, path);
  const planningRecord = recordRoute(page, path);
  const memory = memoryRoute(page, path);
  const record = planningRecord ?? memory;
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
  const [feedback, setFeedback] = useState(outcome);
  const [questionFilter, setQuestionFilter] = useState({
    tag: "",
    search: "",
    unanswered: false,
    updatedFrom: "",
    updatedTo: "",
    revision: 0,
  });
  const [clock, tick] = useState(0);
  const main = useRef<HTMLElement>(null);
  const today = Temporal.Now.plainDateISO(zone).toString();
  const { lists, items, tasksPending } = useWorkspaceData();
  const taskView = page === "today" || page === "calendar";
  const outlook = useTaskOutlook(items, today, lists.length > 0 && taskView);

  const focusOnNavigation = useRef(false);

  function changePage(target: Page, next: string[]) {
    if (!canLeaveDraft()) return;
    if (
      target !== "questions" &&
      (questionFilter.tag ||
        questionFilter.search ||
        questionFilter.unanswered ||
        questionFilter.updatedFrom)
    ) {
      setQuestionFilter({
        tag: "",
        search: "",
        unanswered: false,
        updatedFrom: "",
        updatedTo: "",
        revision: 0,
      });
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

  function go(target: Page, { period, tasks, calendarDay }: PlanningTarget = {}) {
    changePage(
      target,
      period && period !== "any"
        ? ["tasks", period]
        : tasks
          ? ["tasks"]
          : calendarDay
            ? ["day", calendarDay]
            : [],
    );
  }

  // Today opens Questions already narrowed, or straight into a new question.
  function openQuestions(target: QuestionTarget) {
    if (target === "unanswered" || typeof target === "object") {
      setQuestionFilter({
        tag: "",
        search: "",
        unanswered: target === "unanswered",
        updatedFrom: typeof target === "object" ? target.updatedFrom : "",
        updatedTo: typeof target === "object" ? target.updatedTo : "",
        revision: questionFilter.revision + 1,
      });
    }
    changePage("questions", target === "new" ? ["new"] : []);
  }

  // Reset the scroll position for page navigation, preserving it for editors and overlays.
  const section =
    page === "calendar"
      ? JSON.stringify(calendarSection(base, today))
      : page === "settings"
        ? path.slice(0, messageSections.includes(path[1]) ? 2 : 1).join("/")
        : page === "messages"
          ? path.slice(0, 2).join("/")
          : page === "admin"
            ? (path[0] ?? "overview")
            : "";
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

  const notifications = useNotifications();
  useTaskReminders(items, clock, notifications.browser.remind);
  const tools: Tools = {
    mobile: useMediaQuery("(max-width: 1279px)"),
    open: (name) => {
      if (name === "alerts") void notifications.browser.request();
      showModal(name);
    },
    unread: notifications.unread.length,
    settings: (tab) => changePage("settings", [tab]),
  };
  const planning = {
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
  const schedules = (
    <>
      {outlook.checking && <p role="status">Checking repeating tasks…</p>}
      {outlook.unavailable && (
        <div role="alert" className="actions notice">
          The coming dates of repeating tasks are unavailable.
          <button disabled={outlook.fetching} onClick={() => void outlook.retry()}>
            Retry
          </button>
        </div>
      )}
    </>
  );
  function content() {
    switch (page) {
      case "calendar":
        return (
          <>
            {schedules}
            <CalendarView {...display} tasksPending={tasksPending} />
          </>
        );
      case "questions":
        return (
          <Questions
            search={questionFilter.search}
            unanswered={questionFilter.unanswered}
            updatedFrom={questionFilter.updatedFrom}
            updatedTo={questionFilter.updatedTo}
          />
        );
      case "messages":
        return <Messages />;
      case "activity":
        return <Activity />;
      case "admin":
        return admin ? <Admin /> : null;
      case "settings":
        return <Settings outcome={feedback} dismiss={() => setFeedback(null)} />;
      default:
        return (
          <>
            {schedules}
            <Today
              tasksPending={tasksPending}
              checkingSchedules={outlook.checking}
              {...display}
              go={(target) => go("calendar", target)}
              questions={openQuestions}
              quickAccess={
                <QuickAccess
                  today={today}
                  go={(target) => go(target)}
                  search={() => tools.open("search")}
                />
              }
            />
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
              event.target.closest<HTMLElement>(
                "a.record-link, a.record-title, a.action-icon, a.week-chip",
              );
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
                  parent={memory?.parent}
                  details={editing ? { label: detailTitle, path: record.root } : undefined}
                  today={today}
                />
              )
            }
            detail={
              editing
                ? memory
                  ? "Save changes or cancel to return to the previous view."
                  : "Save or cancel to return to the previous view. Changes to a recurring event apply only to the selected date."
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
              <EncryptionAlert />
              <PreservedView mode={record ? "hidden" : "visible"}>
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
                  {memory && <MemoryDetails key={memory.target} route={memory} />}
                </Suspense>
              )}
            </div>
          </TagFilter>
        </main>
        {modal === "alerts" && <NotificationDialog {...notifications} close={closeModal} />}
        {modal === "schedules" && (
          <Dialog title="Repeating tasks" close={closeModal}>
            <Suspense fallback={<p role="status">Loading…</p>}>
              <TaskOccurrences today={today} items={items} />
            </Suspense>
          </Dialog>
        )}
        {modal === "lists" && (
          <Dialog title="Task lists" close={closeModal}>
            <TaskListsDialogContent lists={lists} items={items} />
          </Dialog>
        )}
        {modal === "search" && (
          <Suspense fallback={null}>
            <WorkspaceSearch
              go={go}
              planning={planning}
              close={closeModal}
              showQuestions={(tag, search) => {
                if (!canLeaveDraft()) return;
                setQuestionFilter({
                  tag,
                  search: search.slice(0, 100),
                  unanswered: false,
                  updatedFrom: "",
                  updatedTo: "",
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
