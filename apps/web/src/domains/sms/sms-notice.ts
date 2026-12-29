// The words that a person accepts before DayByDay sends messages. Each record keeps this version, so other words need
// another version here and in SmsNotice on the server, which refuses an answer to an earlier text.
export const noticeVersion = "2026-12-29";

export type PersonalChoice = "reminders" | "commands" | "forwarding" | "previews";

// What account holders agree to for their own phone. Each one is a consent of its own, and none includes another.
export const personalNotice: { id: PersonalChoice; title: string; detail: string }[] = [
  {
    id: "reminders",
    title: "Text me reminders",
    detail: "Before the tasks and events where you turn on a reminder by text.",
  },
  {
    id: "commands",
    title: "Let me act by replying",
    detail:
      "Answer a reminder with DONE to complete a simple task, or with SNOOZE 30 to get it again in 30 minutes. When someone you text writes to you, your answer goes to them. A reply never moves a date.",
  },
  {
    id: "forwarding",
    title: "Tell me when people I text confirm or ask",
    detail: "Then you can answer them from your phone too.",
  },
  {
    id: "previews",
    title: "Show titles, names and questions in my texts",
    detail:
      "Without this, a text says only “a task” or “an event” and when. With it, anyone who sees your screen can read more.",
  },
];

// What account holders accept once, before their first message to somebody who did not agree.
export const responsibilityNotice =
  "I text people on my own responsibility, also when they did not agree to it. I can say where I found each number, and nothing there refuses messages. I write only about a task or an event of mine, I advertise nothing, and I stop when they ask. I know that the provider’s rules ask for their consent and that it can block the service number or the account.";

// What another person agrees to in writing, in their language. It names the account holder and not DayByDay, which that
// person does not know. The account holder keeps the original.
export function participantNotice(sender: string, language: string) {
  const name = sender.trim();
  return language === "fr"
    ? `J’accepte que ${name || "[votre nom]"} m’envoie des textos au sujet de nos rendez-vous et de nos tâches communes : invitations, rappels et réponses à mes questions. Ils proviennent d’un numéro de service. Je peux y mettre fin en tout temps en répondant ARRET. Des frais de messagerie peuvent s’appliquer.`
    : `I agree that ${name || "[your name]"} texts me about our appointments and shared tasks: invitations, reminders and answers to my questions. The texts come from a service number. I can end them at any time by replying STOP. Message charges may apply.`;
}
