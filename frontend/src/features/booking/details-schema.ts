import { z } from "zod";
import { normalizeEgyptianMobile } from "@/lib/phone";

/** Mirrors the API's rules. Each message is a key under `booking.formErrors`. */
export const detailsSchema = z.object({
  name: z.string().trim().min(2, "nameLength").max(100, "nameLength"),
  phone: z
    .string()
    .refine((value) => normalizeEgyptianMobile(value) !== null, "phoneInvalid"),
  email: z
    .string()
    .trim()
    .max(254, "emailInvalid")
    .pipe(z.email("emailInvalid")),
  notes: z.string().trim().max(500, "notesLength"),
});

export type Details = z.infer<typeof detailsSchema>;
export type DetailsField = keyof Details;

export const DETAILS_FIELDS = [
  "name",
  "phone",
  "email",
  "notes",
] as const satisfies readonly DetailsField[];
