export const STEPS = ["service", "staff", "time", "details", "review"] as const;

export type Step = (typeof STEPS)[number];

export const ANY_STAFF = "any";

/** What the visitor has chosen. `staffId` is null for any available person and undefined until they choose. */
export type Selection = {
  serviceId: string | null;
  staffId: string | null | undefined;
  date: string | null;
  startUtc: string | null;
};

const isStep = (value: string | null): value is Step =>
  STEPS.includes(value as Step);

/** The furthest step whose earlier answers are all there. */
export function furthestStep(
  selection: Selection,
  detailsComplete: boolean,
): Step {
  if (!selection.serviceId) return "service";
  if (selection.staffId === undefined) return "staff";
  if (!selection.date || !selection.startUtc) return "time";
  return detailsComplete ? "review" : "details";
}

/** The step to show: the requested one, unless an earlier answer is still missing. */
export function resolveStep(requested: string | null, furthest: Step): Step {
  if (!isStep(requested)) return furthest;
  return STEPS.indexOf(requested) <= STEPS.indexOf(furthest)
    ? requested
    : furthest;
}
