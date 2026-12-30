// The words that only text messages need. What a message came to is in ../messages/message-text.ts, for every channel.

// A company that writes under a name or a short number takes no answers. Nothing of what it sends from is masked.
export const onlySends = ({ maskedNumber }: { maskedNumber: string }) =>
  !/^[+•]/.test(maskedNumber);

const methods = new Map([
  ["web", "in DayByDay"],
  ["form", "on a form"],
  ["email", "by email"],
  ["message", "by written message"],
  ["reply", "by text to the service number"],
  ["spoken", "in person or on the phone"],
]);

export const methodText = (method: string) => methods.get(method) ?? "in writing";
