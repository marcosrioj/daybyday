import { useQuery } from "@tanstack/react-query";
import { UserRoundCheck } from "lucide-react";
import { useSession, useWrite } from "../../providers/session";
import { State } from "../../shared/ui/controls";
import { ListPagination, useListPage, usePageSize } from "../../shared/ui/pagination";
import { channelName } from "../messages/accounts";

// Everybody whom the user blocked, also after their conversations are gone. A person is blocked in their conversation.
export function BlockedPeople() {
  const { api } = useSession();
  const { write, busy, error } = useWrite();
  const query = useQuery({
    queryKey: ["messages", "blocked"],
    queryFn: ({ signal }) => api.blockedPeople(signal),
  });
  const people = query.data ?? [];
  const preference = usePageSize("people");
  const list = useListPage(people, "", preference.size);
  if (query.isSuccess && !people.length) return null;
  return (
    <section className="panel stack" aria-label="Blocked people" ref={list.target} tabIndex={-1}>
      <div>
        <h2>Blocked people</h2>
        <p>
          DayByDay keeps nothing that they write and sends them nothing. Your mailbox still gets
          their email.
        </p>
      </div>
      <State pending={query.isPending} error={query.isError} retry={query.refetch}>
        <ul className="failure-list">
          {list.rows.map((person) => (
            <li key={person.id}>
              <div>
                <strong>{person.name}</strong>
                <small>
                  {channelName(person.channel)}
                  {person.address !== person.name && ` · ${person.address}`}
                </small>
              </div>
              <button
                aria-label={"Unblock " + person.name}
                disabled={busy}
                onClick={() => void write(() => api.blockMessagePerson(person.id, false))}
              >
                <UserRoundCheck aria-hidden />
                Unblock
              </button>
            </li>
          ))}
        </ul>
        <ListPagination
          label="Blocked people pages"
          page={list.page}
          count={list.rows.length}
          total={people.length}
          preference={preference}
          change={list.change}
        />
      </State>
      {error && <p role="alert">{error}</p>}
    </section>
  );
}
