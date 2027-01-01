import { Activity as PreservedView } from "react";
import { useRoute } from "../../shared/lib/route";
import { State } from "../../shared/ui/controls";
import { Conversation } from "./conversation";
import { Drafts } from "./drafts";
import { EmailComposer } from "./email-composer";
import { MessageReplay } from "./message-replay";
import { Inbox } from "./inbox";
import { useMessages } from "./use-messages";

// Keeps the filters while a conversation or the drafts are open. An address alone never sends a message.
export function MessagesPage() {
  const { path, returnTo } = useRoute();
  const status = useMessages();
  const [view, id, messageId] = path;
  const open = view === "view" ? id : undefined;
  return (
    <State
      pending={status.isPending}
      error={status.isError}
      retry={status.refetch}
      keep={!!status.data}
    >
      {status.data && (
        <>
          <PreservedView mode={open || view === "drafts" ? "hidden" : "visible"}>
            <Inbox status={status.data} />
          </PreservedView>
          {view === "drafts" && <Drafts />}
          {open && <Conversation key={open} id={open} status={status.data} />}
          {view === "reprocess" && (
            <MessageReplay
              key={messageId}
              accounts={
                messageId
                  ? status.data.accounts.filter(({ account }) => account.channel === id)
                  : status.data.accounts
              }
              initialId={messageId}
              close={() => returnTo([], true)}
            />
          )}
          {view === "new" && (
            <EmailComposer mode="new" status={status.data} close={() => returnTo([], true)} />
          )}
        </>
      )}
    </State>
  );
}
