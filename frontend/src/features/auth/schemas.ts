import { z } from "zod";

/** These mirror the API's rules. Every message is a key under `formErrors`. */
export const nameRule = z
  .string()
  .trim()
  .min(2, "nameLength")
  .max(100, "nameLength");

const email = z
  .string()
  .trim()
  .max(254, "emailInvalid")
  .pipe(z.email("emailInvalid"));

const newPassword = z
  .string()
  .min(8, "passwordRules")
  .max(128, "passwordRules")
  .regex(/[0-9]/, "passwordRules");

export const loginSchema = z.object({
  email,
  password: z.string().min(1, "passwordRequired").max(128, "passwordRequired"),
});
export const registerSchema = z.object({
  fullName: nameRule,
  email,
  password: newPassword,
});
export const forgotSchema = z.object({ email });
export const resetSchema = z.object({ newPassword });

export type LoginValues = z.infer<typeof loginSchema>;
export type RegisterValues = z.infer<typeof registerSchema>;
export type ForgotValues = z.infer<typeof forgotSchema>;
export type ResetValues = z.infer<typeof resetSchema>;
