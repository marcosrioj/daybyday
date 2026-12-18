import {
  HttpTransportType,
  HubConnectionBuilder,
  LogLevel,
} from "@microsoft/signalr";
export function connect(
  refresh: () => void,
  lock: () => void,
  check: () => void,
) {
  const hub = new HubConnectionBuilder()
    .withUrl("/hub", {
      transport: HttpTransportType.WebSockets,
      skipNegotiation: true,
    })
    .configureLogging(LogLevel.None)
    .withAutomaticReconnect()
    .build();
  hub.on("changed", refresh);
  hub.on("locked", lock);
  hub.onreconnected(refresh);
  hub.onreconnecting(check);
  hub.onclose(check);
  void hub.start().catch(() => {
    /* Polling remains authoritative. */
  });
  return () => {
    void hub.stop();
  };
}
