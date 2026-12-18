import { resolve } from "node:path";
import { mergeConfig, type Plugin } from "vite";
import base from "../vite.config.ts";

const root = resolve(import.meta.dirname, "..");

// Only the explicit dev command loads this plugin. Keep the production entry point unchanged.
const demo: Plugin = {
  name: "daybyday-local-demo",
  apply: "serve",
  load(id) {
    if (id === resolve(root, "src/shared/realtime/connection.ts")) {
      return "export function connect() { return () => {}; }";
    }
  },
  transformIndexHtml() {
    return [
      {
        tag: "script",
        attrs: { type: "module", src: "/dev/main.ts" },
        injectTo: "head-prepend",
      },
      {
        tag: "div",
        attrs: {
          style: "background:#162c50;color:white;padding:4px;text-align:center;font:13px system-ui",
        },
        children: "Local UI demo · Use sample data only · Reload to reset",
        injectTo: "body-prepend",
      },
    ];
  },
};

export default mergeConfig(base, {
  root,
  server: { host: "127.0.0.1", port: 5173, strictPort: true, fs: { allow: [root] } },
  plugins: [demo],
});
