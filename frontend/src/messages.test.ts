import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { test } from "node:test";

type Messages = { [key: string]: string | Messages };

const read = (locale: string): Messages =>
  JSON.parse(
    readFileSync(
      new URL(`../messages/${locale}.json`, import.meta.url),
      "utf8",
    ),
  );

/** Every message as `path: the values and tags it uses`, which both languages must agree on. */
function shape(messages: Messages, path = ""): string[] {
  return Object.entries(messages).flatMap(([key, value]) => {
    if (typeof value !== "string") return shape(value, `${path}${key}.`);
    const names = value.match(/(?<=\{)\w+(?=[,}])|<\w+>/g) ?? [];
    return `${path}${key}: ${[...new Set(names)].sort().join(" ")}`;
  });
}

test("Arabic and English have the same messages with the same values", () => {
  assert.deepEqual(shape(read("ar")).sort(), shape(read("en")).sort());
});
