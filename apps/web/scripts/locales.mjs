import { readFileSync, readdirSync } from "node:fs";
import { join } from "node:path";
import { appLocale } from "../src/shared/constants/app.ts";

const html = readFileSync("index.html", "utf8");
if (appLocale !== "en-CA" || !html.includes(`<html lang="${appLocale}">`))
  throw Error("The app and the initial HTML must both use Canadian English.");

const preferences = readFileSync("src/providers/preferences.tsx", "utf8");
if (!/\bIntlProvider\s+locale=\{appLocale\}/.test(preferences))
  throw Error("Use the app locale for date, time and number formatting.");

for (const file of readdirSync("src", { recursive: true }).filter((name) =>
  /\.tsx?$/.test(name),
)) {
  const source = readFileSync(join("src", file), "utf8");
  if (
    /\bt\(\s*["']|\bsetLocale\(|\b(?:getItem|setItem)\(["']dbd\.locale["']/.test(
      source,
    )
  )
    throw Error(`Remove legacy language selection from ${file}.`);
}

console.log(`App locale verified (${appLocale})`);
