const malaysia = "Asia/Kuala_Lumpur";

const clock = new Intl.DateTimeFormat("en-US", {
  timeZone: malaysia,
  hour: "numeric",
  minute: "2-digit",
});

const day = new Intl.DateTimeFormat("en-GB", {
  timeZone: malaysia,
  weekday: "short",
  day: "numeric",
  month: "short",
});

const calendarDate = new Intl.DateTimeFormat("en-CA", { timeZone: malaysia });

const clockWithSeconds = new Intl.DateTimeFormat("en-US", {
  timeZone: malaysia,
  hour: "numeric",
  minute: "2-digit",
  second: "2-digit",
});

const fullDate = new Intl.DateTimeFormat("en-GB", {
  timeZone: malaysia,
  day: "numeric",
  month: "short",
  year: "numeric",
});

const shortDate = new Intl.DateTimeFormat("en-GB", {
  timeZone: malaysia,
  day: "numeric",
  month: "short",
});

/** "2:37:04 PM" in Malaysia time: attempts are seconds apart (screens spec, Order panel). */
export function formatClock(at: string) {
  return clockWithSeconds.format(new Date(at));
}

/** "17 Dec 2026" in Malaysia time. */
export function formatDate(at: string) {
  return fullDate.format(new Date(at));
}

/** "18 Dec" in Malaysia time. */
export function formatDay(at: string) {
  return shortDate.format(new Date(at));
}

/** How long something took: "0.6 s", "1 min 11 s", "2 h 5 min". */
export function formatDuration(milliseconds: number) {
  const shown = Math.max(milliseconds, 0);
  if (shown < 60000) {
    const seconds = shown / 1000;
    return `${seconds.toFixed(1)} s`;
  }
  const totalSeconds = Math.round(shown / 1000);
  const minutes = Math.floor(totalSeconds / 60);
  if (minutes < 60) {
    return `${minutes} min ${totalSeconds % 60} s`;
  }
  const hours = Math.floor(minutes / 60);
  return `${hours} h ${minutes % 60} min`;
}

/** The time between two stored moments, never one counted from now (screens spec, Order panel). */
export function formatBetween(from: string, to: string) {
  const milliseconds = new Date(to).getTime() - new Date(from).getTime();
  return formatDuration(milliseconds);
}

/** The Malaysian date of a moment, such as "2026-12-14". */
export function malaysianDate(at: string) {
  return calendarDate.format(new Date(at));
}

/** "1:02 PM" today, "Sun 14 Dec, 1:02 PM" on another day, in Malaysia time (screens spec). */
export function formatTime(at: string, now: string) {
  const atDate = new Date(at);
  const nowDate = new Date(now);
  const time = clock.format(atDate);
  const sameDay = calendarDate.format(atDate) === calendarDate.format(nowDate);
  if (sameDay) {
    return time;
  }
  return `${day.format(atDate)}, ${time}`;
}

/** How long before `now` it happened: "just now", "5 min ago", "2 h ago", "3 days ago". */
export function formatAgo(at: string, now: string) {
  const milliseconds = new Date(now).getTime() - new Date(at).getTime();
  const minutes = Math.floor(milliseconds / 60000);
  if (minutes < 1) {
    return "just now";
  }
  if (minutes < 60) {
    return `${minutes} min ago`;
  }
  const hours = Math.floor(minutes / 60);
  if (hours < 24) {
    return `${hours} h ago`;
  }
  const days = Math.floor(hours / 24);
  if (days === 1) {
    return "1 day ago";
  }
  return `${days} days ago`;
}
