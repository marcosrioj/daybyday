import { useLocale } from "../../providers/preferences";
import { useMessages } from "../messages/use-messages";

// What the user can do with text messages, also while no phone is connected.
export function useSms() {
  const query = useMessages();
  return { ...query, data: query.data?.sms ?? undefined };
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

export const smsSettingsPath = ["messages", "sms"];
