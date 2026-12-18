import type { Routine } from "../../shared/types/contracts";

const days = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];

export function simpleSchedule(cron: string) {
  const schedule = /^(\d{1,2}) (\d{1,2}) \* \* (\*|1-5|[0-6])$/.exec(cron);
  if (!schedule) return;
  const [, minute, hour, weekday] = schedule;
  if (+hour > 23 || +minute > 59) return;
  return { hour, minute, weekday };
}

export function scheduleLabel(cron: string) {
  const schedule = simpleSchedule(cron);
  if (!schedule) return "";
  const { hour, minute, weekday } = schedule;
  const repeat =
    weekday === "*" ? "Daily" : weekday === "1-5" ? "Monday to Friday" : days[Number(weekday)];
  return repeat + " · " + hour.padStart(2, "0") + ":" + minute.padStart(2, "0");
}

function next(routine: Routine) {
  return routine.paused || !routine.nextUtc[0] ? Infinity : Date.parse(routine.nextUtc[0]);
}

export function bySchedule(a: Routine, b: Routine) {
  return next(a) - next(b) || byName(a, b);
}

export function byName(a: Routine, b: Routine) {
  return a.name.localeCompare(b.name, "en-CA", { numeric: true });
}
