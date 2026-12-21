import { Fragment } from "react";
import { ChevronLeft, ChevronRight } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import type { Page } from "../../shared/constants/app";
import { RouteLink } from "../../shared/ui/route-link";
import { calendarBase, isDay } from "./planning-route";
import { taskPeriods } from "./outlook";

export function RecordTrail({
  page,
  title,
  base,
  today,
  details,
  parent,
}: {
  page: Page;
  title: string;
  base: string[];
  today: string;
  parent?: "question" | "tag";
  details?: { label: string; path: string[] };
}) {
  const { date } = useLocale();
  const links = [{ label: title, path: [] as string[] }];
  if (page === "activity") links.push({ label: "Interaction", path: base.slice(0, 2) });
  if (parent)
    links.push({ label: parent === "question" ? "Question details" : "Tag details", path: base });
  if (page === "today" && base.length)
    links.push({ label: isDay(base[1]) ? date(base[1]) : "Upcoming", path: base });
  if (page === "calendar") {
    const range = calendarBase(base);
    if (range.length) {
      const label = range[0][0].toUpperCase() + range[0].slice(1);
      const group = range[0] === "tasks" && taskPeriods([], today).find((p) => p.key === range[1]);
      links.push({
        label: group
          ? label + " · " + group.label
          : range[1]
            ? label + " · " + date(range[1])
            : label,
        path: range,
      });
    }
    if (base.length > range.length) links.push({ label: "Series", path: base });
  }
  if (details) links.push(details);
  return (
    <>
      {links.map(({ label, path }, index) => (
        <Fragment key={index}>
          <RouteLink back className="record-crumb" page={page} path={path} title={label}>
            <ChevronLeft aria-hidden />
            <span>{label}</span>
          </RouteLink>
          <ChevronRight aria-hidden />
        </Fragment>
      ))}
    </>
  );
}
