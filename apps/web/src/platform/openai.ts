// The host holds the OpenAI Platform key and the browser never sees it. An admin can choose the model and the
// reasoning level, for email and for text messages.
export const platformLinks = {
  keys: "https://platform.openai.com/api-keys",
  limits: "https://platform.openai.com/settings/organization/limits",
  usage: "https://platform.openai.com/usage",
} as const;

const efforts = new Map([
  ["", "Model default"],
  ["none", "None"],
  ["minimal", "Minimal"],
  ["low", "Low"],
  ["medium", "Medium"],
  ["high", "High"],
  ["xhigh", "Extra high"],
  ["max", "Maximum"],
]);

export const effortLabel = (effort: string) => efforts.get(effort) ?? effort;

// Text messages use the level of email until an admin chooses another one, also the one that the model decides itself.
export const smsEffortLabel = (effort: string) =>
  effort === "" ? "The same as for email" : effortLabel(effort === "default" ? "" : effort);
