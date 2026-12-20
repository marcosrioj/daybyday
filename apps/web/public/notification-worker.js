// Mobile display only. No fetch handler, cache or push subscription.
self.addEventListener("notificationclick", (event) => {
  event.notification.close();
  event.waitUntil(
    (async () => {
      const windows = await self.clients.matchAll({ type: "window", includeUncontrolled: true });
      const app = windows.find((client) => new URL(client.url).pathname === "/");
      if (!app) return self.clients.openWindow("/#/today/overlay/alerts");
      await app.focus();
      app.postMessage("daybyday:open-notifications");
    })(),
  );
});
