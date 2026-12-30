import { useQuery } from "@tanstack/react-query";
import { ChevronRight } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useSession } from "../../providers/session";
import type { MessageAccountStatus, Schema } from "../../shared/types/contracts";
import { ContextHint, State } from "../../shared/ui/controls";
import { RouteLink } from "../../shared/ui/route-link";
import { ProviderLink } from "../planning/editor-controls";
import { channelName, useAccountName } from "../messages/accounts";
import { actorText, resultText, stageText } from "../messages/message-text";
import { messageProblem } from "../messages/message-problems";
import { ProblemCard } from "../messages/problem-card";
import { threadPath, useMessages } from "../messages/use-messages";

type Count = Schema["MessageActivityCountDto"];
type Place = Pick<Count, "channel" | "accountId">;

// The account of a line. A text message names none, because a user has one phone.
const accountOf = (accounts: MessageAccountStatus[], { channel, accountId }: Place) =>
  accounts.find(({ account }) =>
    accountId ? account.id === accountId : account.channel === channel && channel === "sms",
  )?.account;

function Counts({ counts, nameOf }: { counts: Count[]; nameOf: (place: Place) => string }) {
  const names = [...new Set(counts.map(nameOf))];
  if (!names.length) return <p>No message needed a decision in this time.</p>;
  return names.map((name) => (
    <section key={name} className="stack" aria-label={name}>
      <h3>{name}</h3>
      <ul className="message-counts">
        {counts
          .filter((row) => nameOf(row) === name)
          .map((row) => (
            <li key={[row.stage, row.status, row.actor].join(" ")}>
              <strong>{Number(row.count)}</strong>
              <span>
                {resultText({ status: row.status, itemKind: null })}
                <small>
                  {stageText(row.stage)} · {actorText({ actor: row.actor, agent: null })}
                </small>
              </span>
            </li>
          ))}
      </ul>
    </section>
  ));
}

// What came of the messages lately. It holds counts and codes, and no text.
export function MessageActivity() {
  const { api } = useSession();
  const { stamp } = useLocale();
  const accountName = useAccountName();
  const { data: status } = useMessages();
  const query = useQuery({
    queryKey: ["messages", "activity"],
    queryFn: ({ signal }) => api.messageActivity(signal),
  });
  const activity = query.data;
  const nameOf = (place: Place) => {
    const account = accountOf(status?.accounts ?? [], place);
    return account ? accountName(account) : channelName(place.channel) + " · disconnected";
  };
  const failures = activity?.failures ?? [];
  return (
    <State pending={query.isPending} error={query.isError} retry={query.refetch}>
      {activity && (
        <>
          <section className="panel stack" aria-label="Recent activity">
            <div>
              <h2>Recent activity</h2>
              <p>
                What DayByDay did with your messages in the last {Number(activity.days)} days. Each
                message says it as well, in its conversation.
              </p>
            </div>
            <Counts counts={activity.counts} nameOf={nameOf} />
          </section>
          <section className="panel stack" aria-label="Recent failures">
            <h2>Recent failures</h2>
            {failures.length ? (
              <>
                <ul className="failure-list">
                  {failures.map((failure, index) => (
                    <li key={(failure.messageId ?? index) + failure.stage}>
                      <div>
                        <strong>{messageProblem(failure.reason).title}</strong>
                        <small>
                          {stageText(failure.stage)} · {nameOf(failure)}
                        </small>
                        <time dateTime={failure.timeUtc}>{stamp(failure.timeUtc)}</time>
                      </div>
                      {failure.threadId ? (
                        <RouteLink
                          page="messages"
                          path={threadPath(failure.threadId)}
                          className="record-link"
                        >
                          Open the conversation
                          <ChevronRight aria-hidden />
                        </RouteLink>
                      ) : (
                        <ProviderLink href={failure.link} />
                      )}
                    </li>
                  ))}
                </ul>
                {[...new Set(failures.map(({ reason }) => reason))].map((code) => (
                  <ProblemCard key={code} code={code} />
                ))}
                <ContextHint>
                  A message that failed stays as it is, and OpenAI is not asked again. Read it and
                  decide yourself.
                </ContextHint>
              </>
            ) : (
              <p>Nothing failed in this time.</p>
            )}
          </section>
        </>
      )}
    </State>
  );
}
