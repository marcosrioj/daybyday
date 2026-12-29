// The words that a person agrees to before DayByDay texts them. Each record of consent keeps this version, so other words
// need another version here and in SmsNotice on the server, which refuses an answer to an earlier text.
export const noticeVersion = "2026-12-28";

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
      "Text back DONE with the code of a reminder to complete a simple task, or SNOOZE to be reminded later. A reply never moves a date.",
  },
  {
    id: "forwarding",
    title: "Tell me when people I text confirm or ask",
    detail: "The text has a code of your own, so that you can answer from your phone.",
  },
  {
    id: "previews",
    title: "Show titles, names and questions in my texts",
    detail:
      "Without this, a text says only “a task” or “an event” and when. With it, anyone who sees your screen can read more.",
  },
];

// What another person agrees to in writing, in their language. The account holder keeps the original.
export function participantNotice(sender: string, language: string) {
  const name = sender.trim();
  return language === "fr"
    ? `J’accepte que ${name || "[votre nom]"} m’envoie des textos au sujet de nos rendez-vous et de nos tâches communes : invitations, rappels et réponses à mes questions. Ils proviennent d’un numéro de service de DayByDay. Je peux y mettre fin en tout temps en répondant ARRET. Des frais de messagerie peuvent s’appliquer.`
    : `I agree that ${name || "[your name]"} texts me about our appointments and shared tasks: invitations, reminders and answers to my questions. The texts come from a service number of DayByDay. I can end them at any time by replying STOP. Message charges may apply.`;
}
