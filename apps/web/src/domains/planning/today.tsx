import { ArrowRight, CalendarPlus, Plus, Sparkles, CheckCircle2, Circle } from "lucide-react";
import { useSession } from "../../providers/session";
import { createItem } from "./items";
import { newEvent } from "./calendar";
import { Overview } from "./dashboard";
import { QuestionBoard, type QuestionTarget } from "../questions/question-board";
import { useQuestionPulse } from "../questions/question-pulse";
import { daysWithEvents, taskPeriods, type PlanningTarget } from "./outlook";
import { WeekBoard } from "./week-board";
import { useLocale } from "../../providers/preferences";
import type { ReactNode } from "react";
import { useCalendar } from "./google-calendar";
import type { PlanningProps } from "./rows";

export type TodayProps = PlanningProps & {
  tasksPending: boolean;
  checkingSchedules: boolean;
  go: (target?: PlanningTarget) => void;
  questions: (target: QuestionTarget) => void;
  quickAccess?: ReactNode;
};

export function TodayActions({
  open,
  today,
  lists,
}: Pick<PlanningProps, "open" | "today" | "lists">) {
  const calendar = useCalendar(today, 30);
  return (
    <>
      <button
        disabled={!calendar.data?.connected || calendar.isError}
        onClick={() => open(newEvent(today))}
      >
        <CalendarPlus />
        New event
      </button>
      <button
        className="primary"
        disabled={!lists.length}
        onClick={() => open(createItem(lists[0], today))}
      >
        <Plus />
        New task
      </button>
    </>
  );
}

export function Today(props: TodayProps) {
  const { items, today, open, go } = props;
  const calendar = useCalendar(today, 30);
  const { zone } = useLocale();
  const week = daysWithEvents(calendar.data?.events ?? [], today, 7, zone);
  const periods = taskPeriods(
    items.filter((item) => !item.completed),
    today,
  );
  const pulse = useQuestionPulse(today);
  const firstUse = !props.checkingSchedules && items.length === 0 && !!props.lists.length;
  return (
    <div className="stack dashboard">
      {firstUse && <SetupFocus />}
      <Overview {...props} calendar={calendar} periods={periods} pulse={pulse} />
      {props.quickAccess}
      <WeekBoard
        days={week}
        items={items}
        today={today}
        go={go}
        open={open}
        lists={props.lists}
        calendarReady={!!calendar.data?.connected && !calendar.isError}
      />
      <QuestionBoard pulse={pulse} today={today} open={props.questions} />
    </div>
  );
}

function SetupFocus() {
  const { session } = useSession();
  const steps = [
    { label: "Add a task", done: false },
    { label: "Add an event", done: false },
    { label: "Bring in Google data (optional)", done: session.connected },
  ];
  const completed = steps.filter((step) => step.done).length;
  return (
    <section className="setup-focus panel">
      <div>
        <div className="eyebrow">
          <Sparkles aria-hidden />
          Getting started
        </div>
        <h2>Plan your first day</h2>
        <p>
          Add a task for today. Open it to adjust the date or block time on your calendar. To bring
          in existing tasks and events, connect Google and import them from Settings.
        </p>
        <ol className="setup-steps">
          {steps.map(({ label, done }) => (
            <li key={label} data-done={done}>
              {done ? <CheckCircle2 aria-label="Complete" /> : <Circle aria-label="Pending" />}
              {label}
            </li>
          ))}
        </ol>
      </div>
      <div className="setup-meter">
        <span className="metric-label">Setup progress</span>
        <div className="between">
          <strong>{Math.round((completed / steps.length) * 100)}%</strong>
          <button className="primary" onClick={() => document.getElementById("capture")?.focus()}>
            Add first task <ArrowRight />
          </button>
        </div>
        <progress
          className="day-progress"
          aria-label="Setup progress"
          value={completed}
          max={steps.length}
        />
      </div>
    </section>
  );
}
