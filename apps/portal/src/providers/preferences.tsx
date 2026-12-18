import {
  createContext,
  useContext,
  useState,
  useEffect,
  type PropsWithChildren,
} from "react";
import { IntlProvider, useIntl } from "react-intl";
import { defaultZone, locales, zones } from "../shared/constants/app";

type Locale = (typeof locales)[number];
const Preferences = createContext<{
  setLocale: (locale: Locale) => void;
  setZone: (zone: string) => void;
  zone: string;
} | null>(null);
function read(key: string) {
  try {
    return localStorage.getItem("dbd." + key);
  } catch {
    return null;
  }
}
export function PreferencesProvider({ children }: PropsWithChildren) {
  const [locale, setLocale] = useState<Locale>(
    () => locales.find((l) => l === read("locale")) ?? locales[0],
  );
  const [zone, setZone] = useState(() => {
    const z = read("zone");
    return z && zones.includes(z) ? z : defaultZone;
  });
  useEffect(() => {
    document.documentElement.lang = locale;
    try {
      localStorage.setItem("dbd.locale", locale);
      localStorage.setItem("dbd.zone", zone);
    } catch {
      /* Sessão sem armazenamento. */
    }
  }, [zone, locale]);
  return (
    <Preferences.Provider value={{ setLocale, setZone, zone }}>
      <IntlProvider locale={locale} defaultLocale={locale} timeZone={zone}>
        {children}
      </IntlProvider>
    </Preferences.Provider>
  );
}

export function useLocale() {
  const { setLocale, setZone, zone } = useContext(Preferences)!;
  const intl = useIntl();
  const t = (pt: string, en: string) => (intl.locale === "pt-BR" ? pt : en);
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
    locale: intl.locale,
    t,
    setLocale,
    setZone,
    zone,
    date,
    time,
    stamp,
    intl,
  };
}
export type Translator = ReturnType<typeof useLocale>["t"];
