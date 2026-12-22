// The host chooses the OpenAI Platform key and model. The browser only reads their status.
export const platformLinks = {
  keys: "https://platform.openai.com/api-keys",
  limits: "https://platform.openai.com/settings/organization/limits",
  usage: "https://platform.openai.com/usage",
} as const;

const efforts = new Map([
  ["none", "None"],
  ["minimal", "Minimal"],
  ["low", "Low"],
  ["medium", "Medium"],
  ["high", "High"],
  ["xhigh", "Extra high"],
  ["max", "Maximum"],
]);

export const effortLabel = (effort: string) => efforts.get(effort) ?? effort;
