import { smsProviderName } from "../../platform/providers";
import type { MessageAccountStatus, Schema } from "../../shared/types/contracts";
import { useIntegrations } from "../settings/use-integrations";
import { shownNumber } from "../sms/use-sms";

type Account = Schema["MessageAccountDto"];

export const channelName = (channel: string) => (channel === "sms" ? "SMS" : "Email");

// What the other person sees: the address of a mailbox, or the service number.
const senderOf = ({ channel, sender, label }: Account) =>
  channel === "sms" && sender ? shownNumber(sender) : sender || label;

// Names an account in one line: the channel, who carries it and the sender. The names of mail services come from the
// server, like everything else about them.
export function useAccountName() {
  const { data } = useIntegrations();
  return (account: Account) =>
    [
      channelName(account.channel),
      account.channel === "sms"
        ? smsProviderName(account.provider)
        : (data?.find(({ provider }) => provider === account.provider)?.name ?? account.provider),
      senderOf(account),
    ].join(" · ");
}

// Whether the user can do something with an account now. The server looks at it again with every request.
export const can = (status: MessageAccountStatus | undefined, action: string) =>
  !!status?.connected && !status.problem && status.can.includes(action);

export const canReprocess = (status: MessageAccountStatus) =>
  can(status, "capture") && (status.account.channel === "sms" || can(status, "search"));

// Why not, as a code that has words.
export const blockedBy = (status: MessageAccountStatus | undefined, action: string) =>
  !status
    ? "disconnected"
    : (status.problem ?? status.blocked.find(({ name }) => name === action)?.reason ?? null);

export const mailboxesOf = (accounts: MessageAccountStatus[]) =>
  accounts.filter(({ account }) => account.channel === "email");
