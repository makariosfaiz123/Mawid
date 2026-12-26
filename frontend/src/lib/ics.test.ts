import assert from "node:assert/strict";
import { test } from "node:test";
import { createIcs } from "./ics.ts";

const event = {
  id: "42",
  title: "Haircut",
  startUtc: "2026-12-27T08:45:00Z",
  endUtc: "2026-12-27T09:15:00Z",
};

test("writes the event in UTC with CRLF line endings", () => {
  const ics = createIcs(event, new Date("2026-12-26T10:00:00.123Z"));
  assert.equal(
    ics,
    [
      "BEGIN:VCALENDAR",
      "VERSION:2.0",
      "PRODID:-//Mawid//Booking//EN",
      "BEGIN:VEVENT",
      "UID:42@mawid",
      "DTSTAMP:20261226T100000Z",
      "DTSTART:20261227T084500Z",
      "DTEND:20261227T091500Z",
      "SUMMARY:Haircut",
      "END:VEVENT",
      "END:VCALENDAR",
      "",
    ].join("\r\n"),
  );
});

test("escapes text so it cannot add lines or fields", () => {
  const ics = createIcs({ ...event, location: "A, B; C\\D\nEND:VEVENT" });
  assert.ok(ics.includes("LOCATION:A\\, B\\; C\\\\D\\nEND:VEVENT\r\n"));
});

test("folds long Arabic lines at 75 octets without breaking a letter", () => {
  const title = "قص شعر وحلاقة دقن في صالون النخبة للرجال بوسط البلد ".repeat(
    3,
  );
  const ics = createIcs({ ...event, title });
  for (const line of ics.split("\r\n")) {
    assert.ok(new TextEncoder().encode(line).length <= 75, line);
  }
  assert.ok(ics.replaceAll("\r\n ", "").includes(`SUMMARY:${title}`));
});
