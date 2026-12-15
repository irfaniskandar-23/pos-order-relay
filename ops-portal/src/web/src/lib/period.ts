/** The periods `GET /api/orders` takes (API contract). */
export type Period = "lastHour" | "today" | "yesterday" | "last7Days";

export const periods: Period[] = [
  "lastHour",
  "today",
  "yesterday",
  "last7Days",
];

const malaysia = "Asia/Kuala_Lumpur";

const longDate = new Intl.DateTimeFormat("en-GB", {
  timeZone: malaysia,
  weekday: "long",
  day: "numeric",
  month: "long",
  year: "numeric",
});

const oneDay = 24 * 60 * 60 * 1000;

const dayAndMonth = new Intl.DateTimeFormat("en-GB", {
  timeZone: malaysia,
  day: "numeric",
  month: "long",
});

/** "13 December" for a Malaysian date such as "2026-12-13". */
export function shortDayName(date: string) {
  return dayAndMonth.format(new Date(`${date}T00:00:00+08:00`));
}

/** "Sunday 14 December 2026", built from parts so no locale adds a comma. */
function dayName(at: Date) {
  const parts = longDate.formatToParts(at);
  const words: string[] = [];
  for (const part of parts) {
    if (part.type !== "literal") {
      words.push(part.value);
    }
  }
  return words.join(" ");
}

/** The title's period: "Today, Sunday 14 December 2026", or a picked date's name (screens spec). */
export function periodTitle(
  period: Period,
  date: string | undefined,
  countedAt: string | undefined,
) {
  if (date !== undefined) {
    const picked = new Date(`${date}T00:00:00+08:00`);
    return dayName(picked);
  }
  if (period === "lastHour") {
    return "Last hour";
  }
  if (period === "last7Days") {
    return "Last 7 days";
  }
  let label = "Today";
  if (period === "yesterday") {
    label = "Yesterday";
  }
  if (countedAt === undefined) {
    return label;
  }
  let day = new Date(countedAt);
  if (period === "yesterday") {
    day = new Date(day.getTime() - oneDay);
  }
  return `${label}, ${dayName(day)}`;
}
