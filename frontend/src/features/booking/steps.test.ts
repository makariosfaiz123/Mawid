import assert from "node:assert/strict";
import { test } from "node:test";
import { furthestStep, resolveStep, type Selection } from "./steps.ts";

const empty: Selection = {
  serviceId: null,
  staffId: undefined,
  date: null,
  startUtc: null,
};

test("each answer opens the next step", () => {
  const service = { ...empty, serviceId: "s" };
  const anyone = { ...service, staffId: null };
  const day = { ...anyone, date: "2026-12-27" };
  const complete = { ...day, startUtc: "2026-12-27T08:45:00Z" };

  assert.equal(furthestStep(empty, false), "service");
  assert.equal(furthestStep(service, false), "staff");
  assert.equal(furthestStep(anyone, false), "time");
  assert.equal(furthestStep(day, true), "time");
  assert.equal(furthestStep(complete, false), "details");
  assert.equal(furthestStep(complete, true), "review");
});

test("a link cannot skip a step that is still missing an answer", () => {
  assert.equal(resolveStep("review", "time"), "time");
  assert.equal(resolveStep("service", "time"), "service");
  assert.equal(resolveStep("nonsense", "staff"), "staff");
  assert.equal(resolveStep(null, "staff"), "staff");
});
