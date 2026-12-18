import {
  createContext,
  useContext,
  useState,
  useEffect,
  type PropsWithChildren,
} from "react";
import { IntlProvider, useIntl } from "react-intl";
import { defaultZone, appLocale, zones } from "../shared/constants/app";

const Preferences = createContext<{
  setZone: (zone: string) => void;
  zone: string;
} | null>(null);
function readZone() {
  try {
    const zone = localStorage.getItem("dbd.zone");
    if (zone && zones.includes(zone)) return zone;
  } catch {
    // Keep the default when storage is unavailable.
  }
  return defaultZone;
}

export function PreferencesProvider({ children }: PropsWithChildren) {
  const [zone, setZone] = useState(readZone);
  useEffect(() => {
    try {
      localStorage.removeItem("dbd.locale");
      localStorage.setItem("dbd.zone", zone);
    } catch {
      // The selected time zone still works in memory.
    }
  }, [zone]);
  return (
    <Preferences.Provider value={{ setZone, zone }}>
      <IntlProvider
        locale={appLocale}
        defaultLocale={appLocale}
        timeZone={zone}
      >
        {children}
      </IntlProvider>
    </Preferences.Provider>
  );
}

export function useLocale() {
  const { setZone, zone } = useContext(Preferences)!;
  const intl = useIntl();
  const date = (day: string, long = false) =>
    intl.formatDate(day + "T12:00:00Z", {
      timeZone: "UTC",
      day: "numeric",
      month: long ? "long" : "short",
      weekday: long ? "long" : undefined,
    });
  const stamp = (iso: string) =>
    intl.formatDate(iso, { dateStyle: "short", timeStyle: "short" });
  const time = (iso: string) =>
    intl.formatTime(iso, { hour: "2-digit", minute: "2-digit" });
  return {
    setZone,
    zone,
    date,
    time,
    stamp,
    intl,
  };
}
