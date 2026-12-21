import {
  ArrowRight,
  CalendarClock,
  CircleAlert,
  ListChecks,
  ArrowUpRight,
  MessagesSquare,
  type LucideIcon,
} from "lucide-react";
import { Hint } from "../../shared/ui/controls";
import type { TodayProps } from "./today";
import { shift, when } from "../../shared/lib/time";
import { useLocale } from "../../providers/preferences";
import { actionDate } from "./items";
import { Capture } from "./rows";
import { TaskContent } from "./google-tasks";
import type { useCalendar } from "./google-calendar";
import type { QuestionPulse } from "../questions/question-pulse";
import { type taskPeriods, upcomingEvents, weekStart, type TaskPeriod } from "./outlook";

type Props = TodayProps & { calendar: ReturnType<typeof useCalendar>; pulse: QuestionPulse };

type Readout = {
  label: string;
  name: string;
  value: number | string | null;
  pending: boolean;
  text: string;
  urgent?: boolean;
  tone?: "amber";
  action: () => void;
};

function taskStatus(remaining: number | null, pending: boolean, overdue: boolean) {
  if (remaining === null) return pending ? "Checking tasks" : "Tasks unavailable";
  if (overdue) return "Needs attention";
  return remaining ? "On track" : "Up to date";
}

export function Overview({
  items,
  today,
  calendar,
  go,
  lists,
  periods,
  connect,
  tasksPending,
  checkingSchedules,
  pulse,
  questions,
}: Props & { periods: ReturnType<typeof taskPeriods> }) {
  const count = (period: TaskPeriod) =>
    lists.length ? periods.find((filter) => filter.key === period)!.items.length : null;
  const total = items.filter((item) => actionDate(item) === today).length;
  const remaining = count("today");
  const overdue = count("overdue");
  const done = total - (remaining ?? 0);
  const events =
    calendar.isSuccess && calendar.data.connected
      ? upcomingEvents(calendar.data.events, today, Date.now())
      : null;
  const { zone } = useLocale();
  const sunday = shift(weekStart(today), 6);
  const thisWeek = events?.filter((event) => (when(event, zone) ?? "") <= sunday) ?? null;
  const attention = !!overdue;
  const quickStart = !checkingSchedules && !!lists.length && !items.length && !events?.length;
  const eventsToday = events?.filter((event) => when(event, zone) === today) ?? null;
  const open = pulse.unansweredCount === null ? null : pulse.unansweredCount;
  // Each kind of entry keeps its own group, so a number is read with its context.
  const groups: {
    key: "task" | "event" | "question";
    label: string;
    icon: LucideIcon;
    readouts: Readout[];
  }[] = [
    {
      key: "task",
      label: "Tasks",
      icon: ListChecks,
      readouts: [
        {
          label: "Today",
          name: "Tasks today",
          value: remaining,
          pending: tasksPending,
          text: total ? done + " of " + total + " done" : "Scheduled or due",
          action: () => go({ period: "today" }),
        },
        {
          label: "Overdue",
          name: "Tasks overdue",
          value: overdue,
          pending: tasksPending,
          text: "Open from earlier dates",
          urgent: attention,
          action: () => go({ period: "overdue" }),
        },
        {
          label: "Next 7 days",
          name: "Tasks in the next 7 days",
          value: checkingSchedules ? null : count("next"),
          pending: tasksPending || checkingSchedules,
          text: "Starting tomorrow",
          action: () => go({ period: "next" }),
        },
      ],
    },
    {
      key: "event",
      label: "Events",
      icon: CalendarClock,
      readouts: [
        {
          label: "Today",
          name: "Events today",
          value: eventsToday?.length ?? null,
          pending: calendar.isPending,
          text: "Still ahead today",
          action: () => go({ calendarDay: today }),
        },
        {
          label: "This week",
          name: "Events this week",
          value: thisWeek?.length ?? null,
          pending: calendar.isPending,
          text: "Still ahead until Sunday",
          action: () => go(),
        },
      ],
    },
    {
      key: "question",
      label: "Questions",
      icon: MessagesSquare,
      readouts: [
        {
          label: "Unanswered",
          name: "Questions unanswered",
          value: open === null ? null : open + (pulse.moreUnanswered ? "+" : ""),
          pending: pulse.pending,
          text: open === 0 ? "All answered" : "Waiting for an answer",
          tone: open ? "amber" : undefined,
          action: () => questions("unanswered"),
        },
        {
          label: "Updated today",
          name: "Questions updated today",
          value:
            pulse.pending || pulse.error
              ? null
              : pulse.updatedToday + (pulse.updatedTodayTruncated ? "+" : ""),
          pending: pulse.pending,
          text: "Added or edited",
          action: () => questions({ updatedFrom: today, updatedTo: today }),
        },
        {
          label: "This week",
          name: "Questions updated in the last 7 days",
          value:
            pulse.pending || pulse.error ? null : pulse.updatedWeek + (pulse.truncated ? "+" : ""),
          pending: pulse.pending,
          text: "Last 7 days",
          action: () => questions({ updatedFrom: pulse.days[0].day, updatedTo: today }),
        },
      ],
    },
  ];
  return (
    <section className="overview panel" aria-label="Planning overview">
      {quickStart ? (
        <div className="between">
          <h2>
            <ListChecks /> Quick add for today
          </h2>
          <button className="inline-link" onClick={() => go({ tasks: true })}>
            All tasks <ArrowRight />
          </button>
        </div>
      ) : (
        <>
          <div className="readout-groups">
            {groups.map(({ key, label, icon: GroupIcon, readouts }) => (
              <section className="readout-group" data-kind={key} aria-label={label} key={key}>
                <h3 className="kind-tag" data-kind={key}>
                  <GroupIcon aria-hidden />
                  {label}
                </h3>
                <div className="readout-list">
                  {readouts.map(({ label, name, value, pending, text, urgent, tone, action }) => (
                    <button
                      className="readout"
                      key={name}
                      data-urgent={urgent || undefined}
                      data-tone={tone}
                      aria-label={name + ": " + (value ?? "unavailable")}
                      title={
                        name +
                        " · " +
                        (value === null ? (pending ? "Loading…" : "Unavailable") : text)
                      }
                      onClick={action}
                      disabled={value === null}
                    >
                      <span className="metric-label">{label}</span>
                      <strong>{value ?? "—"}</strong>
                      <small>
                        {value === null ? (pending ? "Loading…" : "Unavailable") : text}
                      </small>
                    </button>
                  ))}
                </div>
              </section>
            ))}
          </div>
          <div className="focus-summary">
            <span className={"badge " + (remaining === null ? "" : attention ? "amber" : "green")}>
              {attention ? <CircleAlert aria-hidden /> : <ListChecks aria-hidden />}
              {taskStatus(remaining, tasksPending, attention)}
            </span>
            <div className="day-completion">
              Completed <strong>{remaining === null ? "—" : done}</strong>
              <progress
                className="day-progress"
                aria-label="Tasks completed for today"
                max={total || 1}
                value={done}
              />
              <Hint label="task progress">
                {attention
                  ? "Start with overdue tasks, then review today’s schedule."
                  : "Tasks are grouped by the earlier of their scheduled date and deadline."}
              </Hint>
            </div>
            <button
              className="inline-link"
              disabled={remaining === null}
              title="Open tasks to schedule"
              onClick={() => go({ period: "undated" })}
            >
              No date <strong>{count("undated") ?? "—"}</strong>
              <ArrowUpRight aria-hidden />
            </button>
            <button
              className="inline-link"
              onClick={() => go({ period: attention ? "overdue" : "today" })}
              disabled={remaining === null}
            >
              {attention ? "Review overdue" : "Review today"} <ArrowRight />
            </button>
          </div>
        </>
      )}
      <TaskContent connect={connect}>
        {lists.length > 0 && <Capture day={today} list={lists[0]} />}
      </TaskContent>
    </section>
  );
}
