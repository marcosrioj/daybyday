import { useState } from "react";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { Link2, MailPlus, MessageSquarePlus, MessagesSquare } from "lucide-react";
import { useSession } from "../../providers/session";
import { useRoute } from "../../shared/lib/route";
import type { Entry, MessageStatus } from "../../shared/types/contracts";
import { State } from "../../shared/ui/controls";
import { ListPagination, lastPage, usePageSize, usePageTarget } from "../../shared/ui/pagination";
import { RouteLink } from "../../shared/ui/route-link";
import { SectionTitle } from "../../shared/ui/section-title";
import { recordRoute } from "../planning/record-route";
import { SmsCompose } from "../sms/sms-compose";
import { smsSettingsPath } from "../sms/use-sms";
import { can, mailboxesOf } from "./accounts";
import { EmailComposer } from "./email-composer";
import { LinkConversations } from "./message-linking";
import { MessageReminders } from "./message-reminders";
import { itemKey, ThreadRow } from "./thread-row";
import { messagesOn, smsOn, useMessages } from "./use-messages";

const step = "messages";

function Section({ record, status }: { record: Entry; status: MessageStatus }) {
  const { api } = useSession();
  const { page, path, navigate } = useRoute();
  const route = recordRoute(page, path);
  const [open, action] = route?.tail ?? [];
  const [offset, setOffset] = useState(0);
  const preference = usePageSize("texts");
  const results = usePageTarget((next) => setOffset(next - 1));
  const query = useQuery({
    queryKey: ["messages", "item", record.kind, record.id],
    queryFn: ({ signal }) => api.messageRecord(record.kind, record.id!, signal),
    refetchInterval: 30_000,
  });
  // Those that began with this record and those that the user linked to it.
  const params = {
    itemKind: record.kind,
    itemId: record.id!,
    offset: offset * preference.size,
    limit: preference.size,
  };
  const list = useQuery({
    queryKey: ["messages", "threads", params],
    queryFn: ({ signal }) => api.messageThreads(params, signal),
    refetchInterval: 30_000,
    placeholderData: keepPreviousData,
  });
  const item = query.data;
  const threads = list.data?.items ?? [];
  const total = Number(list.data?.total ?? 0);
  if (list.isSuccess && offset > lastPage(total, preference.size))
    setOffset(lastPage(total, preference.size));
  const { sms } = status;
  const texts =
    smsOn(sms) && !!sms?.phone && (sms.features.participants || sms.participants.length > 0);
  const mails = mailboxesOf(status.accounts).some(
    (mailbox) => can(mailbox, "send") || can(mailbox, "drafts"),
  );
  const close = () => route && navigate(route.root, true);
  const start = (what: string) => () => route && navigate([...route.root, step, what]);
  return (
    <section
      className="stack message-section"
      aria-label="Messages"
      ref={results.target}
      tabIndex={-1}
    >
      <SectionTitle icon={MessagesSquare} tone="cyan" title="Messages" count={total} />
      <State
        pending={query.isPending || list.isPending}
        error={query.isError || list.isError}
        retry={() => Promise.all([query.refetch(), list.refetch()])}
        keep={!!item}
      >
        {item && (
          <>
            <MessageReminders
              item={item}
              status={status}
              ownTimes={record.kind === "task" && !!record.reminders?.length}
            />
            {threads.length > 0 && (
              <ul
                className="message-list"
                aria-label="Conversations"
                aria-busy={list.isPlaceholderData}
              >
                {threads.map((thread) => (
                  <ThreadRow key={thread.id} thread={thread} here={itemKey(item)} />
                ))}
              </ul>
            )}
            <ListPagination
              label="Conversation pages"
              page={offset + 1}
              count={threads.length}
              total={total}
              preference={preference}
              change={results.navigate}
            />
            <div className="actions">
              {texts && route && (
                <button onClick={start("text")}>
                  <MessageSquarePlus aria-hidden />
                  Text a person
                </button>
              )}
              {mails && route && (
                <button onClick={start("email")}>
                  <MailPlus aria-hidden />
                  Write an email
                </button>
              )}
              {status.hasHistory && route && (
                <button onClick={start("link")}>
                  <Link2 aria-hidden />
                  Link a conversation
                </button>
              )}
              {smsOn(sms) && !sms?.phone ? (
                <RouteLink page="settings" path={smsSettingsPath} className="record-link">
                  Connect your phone
                </RouteLink>
              ) : (
                <RouteLink page="settings" path={["messages"]} className="record-link">
                  Message settings
                </RouteLink>
              )}
            </div>
            {open === step && action === "text" && texts && sms && (
              <SmsCompose item={item} status={sms} close={close} />
            )}
            {open === step && action === "email" && mails && (
              <EmailComposer mode="new" item={item} status={status} close={close} />
            )}
            {open === step && action === "link" && <LinkConversations item={item} close={close} />}
          </>
        )}
      </State>
    </section>
  );
}

// The conversations and reminders of one saved task or event. Nothing shows for somebody who uses no channel.
export function RecordMessages({ record }: { record: Entry }) {
  const { data } = useMessages();
  return record.id && data && messagesOn(data) ? (
    <Section key={record.id} record={record} status={data} />
  ) : null;
}
