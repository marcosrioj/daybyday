import { Temporal } from "@js-temporal/polyfill";
import { defaultZone } from "../src/shared/constants/app";
import { createDemo } from "./demo";

const today = Temporal.Now.plainDateISO(defaultZone).toString();
const demo = createDemo(today, { messages: true, email: true });
const fetchAsset = window.fetch.bind(window);

window.fetch = (input, init) => {
  const url = new URL(input instanceof Request ? input.url : input, location.href);
  if (url.origin === location.origin && url.pathname.startsWith("/api/")) {
    return demo(new Request(input instanceof Request ? input : url, init));
  }
  return fetchAsset(input, init);
};
