// How long before an event or a due date a reminder goes out.
const leads = [0, 10, 15, 30, 60, 120, 1440, 2880, 10_080];

function amount(count: number, unit: string) {
  return count + " " + unit + (count === 1 ? "" : "s");
}

export function leadText(minutes: number) {
  if (minutes === 0) return "At the time";
  if (minutes % 1440 === 0) return amount(minutes / 1440, "day") + " before";
  if (minutes % 60 === 0) return amount(minutes / 60, "hour") + " before";
  return amount(minutes, "minute") + " before";
}

// The usual choices, with the saved one among them when it is another.
export const leadChoices = (saved: number) =>
  leads.includes(saved) ? leads : [...leads, saved].sort((a, b) => a - b);
