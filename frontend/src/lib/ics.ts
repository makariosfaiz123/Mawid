type CalendarEvent = {
  id: string;
  title: string;
  startUtc: string;
  endUtc: string;
  location?: string | null;
  description?: string;
};

const escapeText = (text: string) =>
  text.replace(/([\\;,])/g, "\\$1").replace(/\r?\n/g, "\\n");

const toStamp = (instant: string | Date) =>
  new Date(instant).toISOString().replace(/[-:]|\.\d{3}/g, "");

/** RFC 5545 limits a line to 75 octets, so long lines continue on the next one after a space. */
function fold(line: string) {
  const encoder = new TextEncoder();
  let result = "";
  let octets = 0;
  for (const char of line) {
    const size = encoder.encode(char).length;
    if (octets + size > 75) {
      result += "\r\n ";
      octets = 1;
    }
    result += char;
    octets += size;
  }
  return result;
}

/** An iCalendar file with a single event. Times are UTC, so every calendar app converts them correctly. */
export function createIcs(event: CalendarEvent, now = new Date()) {
  const lines = [
    "BEGIN:VCALENDAR",
    "VERSION:2.0",
    "PRODID:-//Mawid//Booking//EN",
    "BEGIN:VEVENT",
    `UID:${event.id}@mawid`,
    `DTSTAMP:${toStamp(now)}`,
    `DTSTART:${toStamp(event.startUtc)}`,
    `DTEND:${toStamp(event.endUtc)}`,
    `SUMMARY:${escapeText(event.title)}`,
    event.location && `LOCATION:${escapeText(event.location)}`,
    event.description && `DESCRIPTION:${escapeText(event.description)}`,
    "END:VEVENT",
    "END:VCALENDAR",
  ];
  return (
    lines
      .filter((line) => !!line)
      .map((line) => fold(line as string))
      .join("\r\n") + "\r\n"
  );
}
