import { useQuery } from "@tanstack/react-query";
import { Search } from "lucide-react";
import { screens } from "./navigation";
import { useSession } from "../providers/session";
import type { Page } from "../shared/constants/app";
import type { Item } from "../shared/types/contracts";
import { actionDate } from "../domains/planning/items";
import { useCalendar } from "../domains/planning/google-calendar";
import { upcomingEvents } from "../domains/planning/outlook";

type Props = {
  items: Item[];
  inboxId?: string;
  today: string;
  go: (page: Page) => void;
  search: () => void;
};

const unansweredLimit = 25;

// Every module in one row, each with the single number that tells you whether to open it.
export function QuickAccess({ items, inboxId, today, go, search }: Props) {
  const { api, session } = useSession();
  const calendar = useCalendar(today, 30);
  const events =
    calendar.isSuccess && calendar.data.connected
      ? upcomingEvents(calendar.data.events, today, Date.now()).length
      : null;
  const unanswered = useQuery({
    queryKey: ["questions", { unanswered: true, offset: 0, limit: unansweredLimit }],
    queryFn: ({ signal }) =>
      api.questions({ unanswered: true, offset: 0, limit: unansweredLimit }, signal),
    staleTime: 30_000,
  });
  const open = items.filter((item) => !item.completed);
  const inbox = open.filter((item) => item.listId === inboxId && !actionDate(item)).length;
  const questions = unanswered.data
    ? unanswered.data.items.length + (unanswered.data.hasMore ? "+" : "")
    : null;
  const tiles: { page: Page; stat: string; tone?: string }[] = [
    {
      page: "inbox",
      stat: session.connected ? (inbox ? inbox + " to schedule" : "Clear") : "Not connected",
      tone: inbox ? "amber" : undefined,
    },
    { page: "tasks", stat: session.connected ? open.length + " open" : "Not connected" },
    {
      page: "calendar",
      stat: events === null ? "Next 30 days" : events + " upcoming",
    },
    {
      page: "questions",
      stat:
        questions === null
          ? "Your answers"
          : questions === "0"
            ? "All answered"
            : questions + " unanswered",
      tone: questions && questions !== "0" ? "amber" : undefined,
    },
    { page: "tags", stat: "Browse topics" },
    { page: "activity", stat: "Recent changes" },
    {
      page: "settings",
      stat: session.connected ? "Google on" : "Connect Google",
      tone: session.connected ? "green" : "amber",
    },
  ];
  return (
    <nav className="quick-access" aria-label="Quick access">
      {tiles.map(({ page, stat, tone }) => {
        const { icon: Icon, title } = screens[page];
        return (
          <button
            key={page}
            data-page={page}
            onClick={() => go(page)}
            aria-label={title + " · " + stat}
          >
            <span className="tile-icon" aria-hidden>
              <Icon />
            </span>
            <span className="tile-text">
              <strong>{title}</strong>
              <small data-tone={tone}>{stat}</small>
            </span>
          </button>
        );
      })}
      <button data-page="search" onClick={search} aria-label="Search DayByDay">
        <span className="tile-icon" aria-hidden>
          <Search />
        </span>
        <span className="tile-text">
          <strong>Search</strong>
          <small>Ctrl K</small>
        </span>
      </button>
    </nav>
  );
}
