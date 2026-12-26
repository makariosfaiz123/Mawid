/** The sun crosses the sky between these hours; every bookable time sits somewhere on its path. */
const SUNRISE = 9;
const SUNSET = 21;

export type Sky = "morning" | "noon" | "dusk" | "night";

/** "10:30" becomes 10.5. */
export function hourOf(localTime: string) {
  const [hours, minutes] = localTime.split(":").map(Number);
  return hours + minutes / 60;
}

export function skyAt(hour: number): Sky {
  if (hour < 12) return "morning";
  if (hour < 16) return "noon";
  return hour < 18 ? "dusk" : "night";
}

/** Where the sun is at an hour, in percent of the sky. The day runs in reading direction. */
export function sunAt(hour: number, rtl: boolean) {
  const angle = (Math.PI * (hour - SUNRISE)) / (SUNSET - SUNRISE);
  return {
    x: 50 - (rtl ? -44 : 44) * Math.cos(angle),
    y: 100 - 84 * Math.sin(angle),
  };
}

/** The hour under a horizontal position, the reverse of `sunAt`. */
export function hourUnder(xPercent: number, rtl: boolean) {
  const cosine = (50 - xPercent) / (rtl ? -44 : 44);
  const angle = Math.acos(Math.min(1, Math.max(-1, cosine)));
  return SUNRISE + (angle / Math.PI) * (SUNSET - SUNRISE);
}

/** Index of the entry closest to an hour. */
export function nearest(hours: readonly number[], hour: number) {
  let best = 0;
  hours.forEach((candidate, index) => {
    if (Math.abs(candidate - hour) < Math.abs(hours[best] - hour)) best = index;
  });
  return best;
}
