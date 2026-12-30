import { useQuery } from "@tanstack/react-query";
import { useSession } from "../../providers/session";
import type { MessageStatus, SmsStatus } from "../../shared/types/contracts";

// Text messages belong to the installation, so everything about them stays out of sight until an admin turns them on.
export const smsOn = (status?: SmsStatus | null) =>
  status?.mode === "simulation" || status?.mode === "live";

// Messages show for whoever can use a channel, and for whoever has something saved from when they could.
export const messagesOn = (status?: MessageStatus) =>
  !!status &&
  (status.hasHistory ||
    smsOn(status.sms) ||
    status.accounts.some(({ account, connected }) => account.channel === "email" && connected));

// Somebody who copies earlier email watches how far it came.
const copying = (status?: MessageStatus) =>
  !!status?.accounts.some(({ import: copy }) => copy && !copy.finishedUtc);

// The accounts of the signed-in user and what each of them can do now.
export function useMessages() {
  const { api } = useSession();
  return useQuery({
    queryKey: ["messages", "status"],
    queryFn: ({ signal }) => api.messages(signal),
    staleTime: 15_000,
    refetchInterval: ({ state: { data } }) =>
      copying(data) ? 5_000 : messagesOn(data) ? 30_000 : false,
  });
}

export const threadPath = (id: string) => ["view", id];

// What follows a parent in the address of a page, or nothing when the page is somewhere else.
export const after = (parent: string[], path: string[]) =>
  parent.every((part, index) => part === path[index]) ? path.slice(parent.length) : [];
