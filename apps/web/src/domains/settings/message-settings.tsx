import { Bot, History, Inbox, Smartphone } from "lucide-react";
import { useRoute } from "../../shared/lib/route";
import { RouteLink } from "../../shared/ui/route-link";
import { SmsSettings } from "../sms/sms-settings";
import { MessageAccounts } from "./mailboxes";
import { MessageActivity } from "./message-activity";
import { MessageAiSettings } from "./message-ai";

const sections = [
  ["", "Accounts", Inbox],
  ["sms", "SMS", Smartphone],
  ["ai", "AI", Bot],
  ["activity", "Recent activity", History],
] as const;

// Everything about the messages of the user in one place. Somebody with only a mailbox never needs the page of the phone.
export function MessageSettings() {
  const { path } = useRoute();
  const current = sections.find(([id]) => id === path[1])?.[0] ?? "";
  return (
    <>
      <nav className="tabs" aria-label="Message settings">
        {sections.map(([id, name, Icon]) => (
          <RouteLink
            key={id}
            aria-current={current === id ? "page" : undefined}
            page="settings"
            path={id ? ["messages", id] : ["messages"]}
          >
            <Icon aria-hidden />
            {name}
          </RouteLink>
        ))}
      </nav>
      {current === "sms" ? (
        <SmsSettings />
      ) : current === "ai" ? (
        <MessageAiSettings />
      ) : current === "activity" ? (
        <MessageActivity />
      ) : (
        <MessageAccounts />
      )}
    </>
  );
}
