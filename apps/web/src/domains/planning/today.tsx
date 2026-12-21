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
  const { session } = useSession();
  if (!session.connected) return null;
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
  const { session } = useSession();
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
      {(!session.connected || firstUse) && <SetupFocus connect={props.connect} />}
      {session.connected && (
        <Overview {...props} calendar={calendar} periods={periods} pulse={pulse} />
      )}
      {props.quickAccess}
      {session.connected && (
        <WeekBoard
          days={week}
          items={items}
          today={today}
          go={go}
          open={open}
          lists={props.lists}
          calendarReady={!!calendar.data?.connected && !calendar.isError}
        />
      )}
      <QuestionBoard pulse={pulse} today={today} open={props.questions} />
    </div>
  );
}

function SetupFocus({ connect }: Pick<PlanningProps, "connect">) {
  const { session } = useSession();
  const steps = [
    { label: "Configure Google", done: session.configured },
    { label: "Connect your account", done: session.connected },
    { label: "Add a task", done: false },
  ];
  const completed = steps.filter((step) => step.done).length;
  return (
    <section className="setup-focus panel">
      <div>
        <div className="eyebrow">
          <Sparkles aria-hidden />
          Getting started
        </div>
        <h2>{session.connected ? "Plan your first day" : "Plan your day with Google"}</h2>
        <p>
          {session.connected
            ? "Add a task for today. Open it to adjust the date or block time on your calendar."
            : "Connect Google Tasks and Calendar to see your lists and events here. Questions and activity are available now."}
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
          <button
            className="primary"
            onClick={
              session.connected ? () => document.getElementById("capture")?.focus() : connect
            }
          >
            {session.connected ? "Add first task" : "Open Google settings"} <ArrowRight />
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
