import { useEffect, useEffectEvent, useRef, useState } from "react";
import { toast } from "sonner";
import { useSession } from "../../providers/session";
import { parseRoute, visit } from "../../shared/lib/route";
import type { MessageNotification } from "../../shared/types/contracts";

function permission() {
  return window.isSecureContext && typeof window.Notification?.requestPermission === "function"
    ? Notification.permission
    : "unavailable";
}

function openBell() {
  // Keep an open capture or confirmation intact when the OS focuses this tab.
  if (document.querySelector("dialog[open]")) return;
  const { page, path } = parseRoute(location.hash);
  visit(page, [...path, "overlay", "alerts"]);
}

function summary(item: MessageNotification) {
  const sms = item.channel === "sms";
  if (item.kind === "decision")
    return sms ? "A text message needs your review." : "An email needs your review.";
  return (
    (item.itemKind === "task" ? "Task" : "Event") +
    (sms ? " created from a text message." : " created from email.")
  );
}

export function useBrowserNotifications() {
  const { api } = useSession();
  const [status, setStatus] = useState(permission);
  const [requesting, setRequesting] = useState(false);
  const [failed, setFailed] = useState(false);
  const active = useRef(new Set<Notification>());

  useEffect(() => {
    const notices = active.current;
    const refresh = () => setStatus(permission());
    function receive(event: MessageEvent) {
      if (event.data === "daybyday:open-notifications" && !api.disposed()) openBell();
    }
    window.addEventListener("focus", refresh);
    document.addEventListener("visibilitychange", refresh);
    navigator.serviceWorker?.addEventListener("message", receive);
    return () => {
      window.removeEventListener("focus", refresh);
      document.removeEventListener("visibilitychange", refresh);
      navigator.serviceWorker?.removeEventListener("message", receive);
      for (const notice of notices) notice.close();
      notices.clear();
    };
  }, [api]);

  // Browsers require a user gesture. Dismissing the prompt allows another try on the next click.
  async function request() {
    const current = permission();
    setStatus(current);
    if (current !== "default" || requesting || api.disposed()) return;
    setRequesting(true);
    setFailed(false);
    try {
      setStatus(await Notification.requestPermission());
    } catch {
      setFailed(true);
    } finally {
      setRequesting(false);
    }
  }

  const invite = useEffectEvent(() =>
    toast("Get browser notifications for reminders, new records and messages to review.", {
      action: { label: "Enable alerts", onClick: request },
      duration: 8_000,
    }),
  );
  useEffect(() => {
    if (status !== "default") return;
    const invitation = invite();
    return () => {
      toast.dismiss(invitation);
    };
  }, [status]);

  async function notify(body: string, tag: string, onClick: () => void) {
    // A lock screen may be public. Only the signed-in app shows the generated title.
    const options = { body, tag };
    try {
      const notice = new Notification("DayByDay", options);
      active.current.add(notice);
      notice.onshow = () => setFailed(false);
      notice.onclose = () => active.current.delete(notice);
      notice.onerror = () => {
        active.current.delete(notice);
        setFailed(true);
      };
      notice.onclick = () => {
        notice.close();
        if (!api.disposed()) {
          window.focus();
          onClick();
        }
      };
    } catch {
      // Some mobile browsers only support persistent notifications from a service worker.
      try {
        await navigator.serviceWorker.register("/notification-worker.js");
        const registration = await navigator.serviceWorker.ready;
        if (!api.disposed() && permission() === "granted") {
          await registration.showNotification("DayByDay", options);
          setFailed(false);
        }
      } catch {
        setFailed(true);
      }
    }
  }

  const show = (item: MessageNotification) =>
    notify(summary(item), "daybyday-" + item.id, openBell);

  function announce(items: MessageNotification[]) {
    if (!items.length || api.disposed()) return;
    const current = permission();
    setStatus(current);
    const text = items.length === 1 ? summary(items[0]) : items.length + " new notifications.";
    toast.success(text, {
      action:
        current === "default"
          ? { label: "Enable browser notifications", onClick: request }
          : undefined,
    });
    if (current === "granted") {
      for (const item of items) void show(item);
    }
  }

  // A task reminder fell due. The lock screen only says that one did, never which task.
  function remind(titles: string[], open: () => void) {
    if (!titles.length || api.disposed()) return;
    const current = permission();
    setStatus(current);
    toast(
      titles.length === 1
        ? "Reminder: " + (titles[0] || "Untitled task")
        : titles.length + " task reminders are due.",
      { duration: 12_000, action: { label: "Open", onClick: open } },
    );
    if (current === "granted")
      void notify("A task reminder is due.", "daybyday-reminders", () => {});
  }

  return { status, requesting, failed, request, announce, remind };
}
