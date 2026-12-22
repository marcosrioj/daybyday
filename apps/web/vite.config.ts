import { readFileSync, writeFileSync } from "node:fs";
import { resolve } from "node:path";
import { renderToStaticMarkup } from "react-dom/server";
import { runnerImport, type Plugin } from "vite";
import { defineConfig } from "vitest/config";
import react from "@vitejs/plugin-react";
import tailwindcss from "@tailwindcss/vite";

// Write each public page with its text in the HTML. A provider that reviews the privacy statement may not run scripts.
function writePublicPages(): Plugin {
  let folder = "";
  return {
    name: "public-pages",
    apply: "build",
    configResolved(config) {
      folder = resolve(config.root, config.build.outDir);
    },
    async closeBundle() {
      const { publicPage, publicPages } = (
        await runnerImport<typeof import("./src/domains/settings/public-page")>(
          "./src/domains/settings/public-page.tsx",
        )
      ).module;
      const shell = readFileSync(resolve(folder, "index.html"), "utf8");
      const root = '<div id="root"></div>';
      const title = "<title>DayByDay</title>";
      if (!shell.includes(root) || !shell.includes(title))
        throw new Error("index.html has no place for the public pages");
      for (const [path, page] of publicPages) {
        const html = renderToStaticMarkup(publicPage(path));
        writeFileSync(
          resolve(folder, path.slice(1) + ".html"),
          shell
            .replace(title, () => `<title>${page.title} - DayByDay</title>`)
            .replace(root, () => `<div id="root">${html}</div>`),
        );
      }
    },
  };
}

export default defineConfig({
  plugins: [react(), tailwindcss(), writePublicPages()],
  test: { environment: "jsdom", include: ["tests/**/*.test.ts*"] },
});
