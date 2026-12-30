import { useEffect, useEffectEvent, useRef } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { CalendarCheck, Check, CheckCheck, ListChecks, RefreshCw } from "lucide-react";
import { toast } from "sonner";
import { useLocale } from "../../providers/preferences";
import { useSession } from "../../providers/session";
import type { MessageNotification } from "../../shared/types/contracts";
import { Dialog, EmptyState, IconButton, State } from "../../shared/ui/controls";
import { RouteLink } from "../../shared/ui/route-link";
import { recordDestination } from "../planning/record-route";
import { useBrowserNotifications } from "./browser-notifications";

const key = ["message-notifications"];
const readError = "Could not mark notifications as read. Please try again.";

export function useNotifications() {
  const { api } = useSession();
  const client = useQueryClient();
  const browser = useBrowserNotifications();
  const announce = useEffectEvent(browser.announce);
  const query = useQuery({
    queryKey: key,
    queryFn: ({ signal }) => api.messageNotifications(signal),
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
    if (arrivals.some((item) => item.itemKind === "task"))
      void client.invalidateQueries({ queryKey: ["tasks"] });
    if (arrivals.some((item) => item.itemKind === "event"))
      void client.invalidateQueries({ queryKey: ["calendar"] });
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
      client.setQueryData<MessageNotification[]>(key, (items) =>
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
          <p>Messages that create records or need your review will appear here.</p>
        </EmptyState>
      )}
      {items.length > 0 && (
        <>
          <ul className="notification-list">
            {items.map((item) => {
              const task = item.itemKind === "task";
              const Icon = task ? ListChecks : CalendarCheck;
              const review = item.kind === "decision";
              const title = item.title || (review ? "Review message" : "Record unavailable");
              const destination =
                !review && item.itemId && item.title
                  ? recordDestination(
                      "calendar",
                      [],
                      task
                        ? { kind: "task", id: item.itemId, listId: item.listId ?? "@default" }
                        : { kind: "event", id: item.itemId },
                    )
                  : {
                      page: "messages" as const,
                      path: item.threadId ? ["view", item.threadId] : [],
                    };
              return (
                <li key={item.id} data-unread={!item.read}>
                  <span className="notification-icon">
                    <Icon aria-hidden />
                  </span>
                  <div>
                    <div className="notification-meta">
                      <span>
                        {review ? "Review" : task ? "Task created" : "Event created"} ·{" "}
                        {item.channel === "sms" ? "SMS" : "Email"}
                      </span>
                      <time dateTime={item.createdUtc}>{stamp(item.createdUtc)}</time>
                    </div>
                    <RouteLink
                      {...destination}
                      replace
                      onNavigate={() => {
                        if (!item.read) mark.mutate([item.id]);
                      }}
                    >
                      {title}
                    </RouteLink>
                  </div>
                  {!item.read && (
                    <IconButton
                      label={"Mark as read · " + title}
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
