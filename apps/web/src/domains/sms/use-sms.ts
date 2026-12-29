import { useQuery } from "@tanstack/react-query";
import { useLocale } from "../../providers/preferences";
import { useSession } from "../../providers/session";
import type { SmsStatus } from "../../shared/types/contracts";

// Most installations have no text messages, so everything about them stays out of sight until the server says otherwise.
export const smsOn = (status?: SmsStatus) =>
  status?.mode === "simulation" || status?.mode === "live";

// What the signed-in user can do with text messages now.
export function useSms() {
  const { api } = useSession();
  return useQuery({
    queryKey: ["sms", "status"],
    queryFn: ({ signal }) => api.sms(signal),
    staleTime: 15_000,
    refetchInterval: ({ state }) => (smsOn(state.data) ? 30_000 : false),
  });
}

// Prices arrive in millionths of a currency unit. A segment costs less than a cent, so the cents alone would say nothing.
export function useMoney() {
  const { intl } = useLocale();
  return (micros: number | string, currency: string) =>
    intl.formatNumber(Number(micros) / 1_000_000, {
      style: "currency",
      currency,
      minimumFractionDigits: 2,
      maximumFractionDigits: 4,
    });
}

// The service number as a phone shows it.
export const shownNumber = (number: string) =>
  number.replace(/^\+1(\d{3})(\d{3})(\d{4})$/, "+1 $1-$2-$3");

export const smsSettingsPath = ["integrations", "sms"];
export const threadPath = (id: string) => ["view", id];

// What follows a parent in the address of a page, or nothing when the page is somewhere else.
export const after = (parent: string[], path: string[]) =>
  parent.every((part, index) => part === path[index]) ? path.slice(parent.length) : [];
