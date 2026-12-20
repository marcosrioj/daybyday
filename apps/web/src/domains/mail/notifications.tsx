import { useEffect, useEffectEvent, useRef } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { CalendarCheck, Check, CheckCheck, ListChecks, RefreshCw } from "lucide-react";
import { toast } from "sonner";
import { useLocale } from "../../providers/preferences";
import { useSession } from "../../providers/session";
import type { MailNotification } from "../../shared/types/contracts";
import { Dialog, EmptyState, IconButton, State } from "../../shared/ui/controls";
import { RouteLink } from "../../shared/ui/route-link";
import { recordDestination } from "../planning/record-route";
import { useBrowserNotifications } from "./browser-notifications";

const key = ["mail-notifications"];
const readError = "Could not mark notifications as read. Please try again.";

export function useNotifications() {
  const { api } = useSession();
  const client = useQueryClient();
  const browser = useBrowserNotifications();
  const announce = useEffectEvent(browser.announce);
  const query = useQuery({
    queryKey: key,
    queryFn: ({ signal }) => api.mailNotifications(signal),
    refetchInterval: 15_000,
    refetchIntervalInBackground: browser.status === "granted",
    refetchOnWindowFocus: "always",
  });
  const previous = useRef<Set<string> | null>(null);
  useEffect(() => {
    if (!query.data) return;
    // The first read restores the inbox. Only subsequent arrivals warrant a live announcement.
    const known = previous.current;
    previous.current = new Set(query.data.map((item) => item.id));
    if (!known) return;
    const arrivals = query.data.filter((item) => !known.has(item.id));
    if (arrivals.some((item) => item.kind === "task"))
      void client.invalidateQueries({ queryKey: ["google-tasks"] });
    if (arrivals.some((item) => item.kind === "event"))
      void client.invalidateQueries({ queryKey: ["google-calendar"] });
    announce(arrivals.filter((item) => !item.read));
  }, [client, query.data]);

  const mark = useMutation({
    mutationFn: async (ids: string[]) => {
      if (!(await api.markNotificationsRead(ids))) throw new Error(readError);
    },
    onSuccess: async (_, ids) => {
      if (api.disposed()) return;
      // A poll might have started before the write, or returned a newer item during it.
      await client.cancelQueries({ queryKey: key });
      if (api.disposed()) return;
      client.setQueryData<MailNotification[]>(key, (items) =>
        items?.map((item) => (ids.includes(item.id) ? { ...item, read: true } : item)),
      );
      void client.invalidateQueries({ queryKey: key });
    },
    onError: () => {
      if (!api.disposed()) toast.error(readError);
    },
  });
  const items = query.data ?? [];
  return {
    query,
    mark,
    browser,
    items,
    unread: items.filter((item) => !item.read).map((item) => item.id),
  };
}

type Props = ReturnType<typeof useNotifications> & { close: () => void };

export function NotificationDialog({ query, mark, browser, items, unread, close }: Props) {
  const { stamp } = useLocale();
  return (
    <Dialog title="Notifications" close={close}>
      <div className="notification-bar">
        <strong>{query.data && unread.length + " unread"}</strong>
        {unread.length > 0 && (
          <button
            className="inline-link"
            disabled={mark.isPending}
            onClick={() => mark.mutate(unread)}
          >
            <CheckCheck aria-hidden /> Mark all as read
          </button>
        )}
        <IconButton
          label="Refresh notifications"
          disabled={query.isFetching}
          onClick={() => void query.refetch()}
        >
          <RefreshCw />
        </IconButton>
      </div>
      <div className="notification-permission hint" role="status">
        {browser.status === "default" && (
          <button className="inline-link" disabled={browser.requesting} onClick={browser.request}>
            Enable browser notifications
          </button>
        )}
        {browser.status === "granted" &&
          !browser.failed &&
          "Browser notifications are on. Keep this tab open for alerts."}
        {browser.status === "denied" &&
          "Browser notifications are blocked. Allow notifications in this site's settings."}
        {browser.status === "unavailable" &&
          "Browser notifications are unavailable here. You can still check the bell."}
        {browser.failed && <p>Could not enable alerts. Check your browser and device settings.</p>}
      </div>
      {mark.isError && <p role="alert">{readError}</p>}
      <State pending={query.isPending} error={query.isError} retry={() => query.refetch()} />
      {query.isSuccess && !items.length && (
        <EmptyState title="No notifications.">
          <p>
            When OpenAI reviews an email and Google creates a task or event, it will appear here.
          </p>
        </EmptyState>
      )}
      {items.length > 0 && (
        <>
          <p className="hint">Created from Gmail after OpenAI review</p>
          <ul className="notification-list">
            {items.map((item) => {
              const task = item.kind === "task";
              const Icon = task ? ListChecks : CalendarCheck;
              const destination = recordDestination(
                task ? "tasks" : "calendar",
                [],
                task
                  ? { kind: "task", id: item.recordId, listId: item.listId! }
                  : { kind: "event", id: item.recordId },
              );
              return (
                <li key={item.id} data-unread={!item.read}>
                  <span className="notification-icon">
                    <Icon aria-hidden />
                  </span>
                  <div>
                    <div className="notification-meta">
                      <span>{task ? "Task created" : "Event created"}</span>
                      <time dateTime={item.createdUtc}>{stamp(item.createdUtc)}</time>
                    </div>
                    <RouteLink
                      {...destination}
                      replace
                      onNavigate={() => {
                        if (!item.read) mark.mutate([item.id]);
                      }}
                    >
                      {item.title}
                    </RouteLink>
                  </div>
                  {!item.read && (
                    <IconButton
                      label={"Mark as read · " + item.title}
                      disabled={mark.isPending}
                      onClick={() => mark.mutate([item.id])}
                    >
                      <Check />
                    </IconButton>
                  )}
                </li>
              );
            })}
          </ul>
        </>
      )}
    </Dialog>
  );
}
