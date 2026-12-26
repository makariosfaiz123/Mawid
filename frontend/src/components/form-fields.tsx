"use client";

import { EyeIcon, EyeOffIcon } from "lucide-react";
import { useTranslations } from "next-intl";
import { useState, type ComponentProps, type ReactNode } from "react";
import type { FieldValues, Path, UseFormReturn } from "react-hook-form";
import {
  Field,
  FieldDescription,
  FieldError,
  FieldLabel,
} from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import { ApiError } from "@/lib/api/errors";
import { cn } from "@/lib/utils";

type FormErrorKey = Parameters<
  ReturnType<typeof useTranslations<"formErrors">>
>[0];

type Shared = {
  id: string;
  label: string;
  hint?: ReactNode;
  /** A key under `formErrors`, as set by the schemas and by `showServerErrors`. */
  error?: string;
};

/** Ties a control to its label, hint and error for everyone, including screen readers. */
function FieldShell({
  id,
  label,
  hint,
  error,
  children,
}: Shared & { children: ReactNode }) {
  const t = useTranslations("formErrors");
  return (
    <Field data-invalid={!!error}>
      <FieldLabel htmlFor={id}>{label}</FieldLabel>
      {children}
      {error ? (
        <FieldError id={`${id}-note`}>{t(error as FormErrorKey)}</FieldError>
      ) : (
        hint && <FieldDescription id={`${id}-note`}>{hint}</FieldDescription>
      )}
    </Field>
  );
}

const controlProps = ({ id, hint, error }: Shared) => ({
  id,
  "aria-invalid": !!error,
  "aria-describedby": error || hint ? `${id}-note` : undefined,
});

/** Emails, phones and addresses read left to right in both languages, but line up with the other fields. */
const LEFT_TO_RIGHT = { dir: "ltr" } as const;

export function TextField({
  id,
  label,
  hint,
  error,
  ltr = false,
  className,
  ...props
}: Shared & { ltr?: boolean } & ComponentProps<"input">) {
  const shared = { id, label, hint, error };
  return (
    <FieldShell {...shared}>
      <Input
        {...props}
        {...controlProps(shared)}
        {...(ltr && LEFT_TO_RIGHT)}
        className={cn(ltr && "rtl:text-end", className)}
      />
    </FieldShell>
  );
}

export function AreaField({
  id,
  label,
  hint,
  error,
  ...props
}: Shared & ComponentProps<"textarea">) {
  const shared = { id, label, hint, error };
  return (
    <FieldShell {...shared}>
      <Textarea {...props} {...controlProps(shared)} />
    </FieldShell>
  );
}

export function SelectField({
  id,
  label,
  hint,
  error,
  ...props
}: Shared & ComponentProps<"select">) {
  const shared = { id, label, hint, error };
  return (
    <FieldShell {...shared}>
      <Select {...props} {...controlProps(shared)} />
    </FieldShell>
  );
}

/** The system's own list: it works the same with a keyboard, a screen reader and a phone. */
export function Select({ className, ...props }: ComponentProps<"select">) {
  return (
    <select
      {...props}
      className={cn(
        "h-11 w-full min-w-0 rounded-lg border border-input bg-card px-3 text-base text-card-foreground outline-none focus-visible:border-ring focus-visible:ring-3 focus-visible:ring-ring/50 disabled:opacity-50 aria-invalid:border-destructive aria-invalid:ring-3 aria-invalid:ring-destructive/20",
        className,
      )}
    />
  );
}

export function PasswordField({
  id,
  label,
  hint,
  error,
  className,
  ...props
}: Shared & ComponentProps<"input">) {
  const t = useTranslations("auth");
  const [visible, setVisible] = useState(false);
  const shared = { id, label, hint, error };
  const Icon = visible ? EyeOffIcon : EyeIcon;

  return (
    <FieldShell {...shared}>
      <div dir="ltr" className="relative">
        <Input
          {...props}
          {...controlProps(shared)}
          type={visible ? "text" : "password"}
          autoCapitalize="none"
          spellCheck={false}
          className={cn("pe-12", className)}
        />
        <button
          type="button"
          aria-pressed={visible}
          aria-label={t("showPassword")}
          onClick={() => setVisible((now) => !now)}
          className="absolute inset-y-0 end-0 flex w-11 items-center justify-center rounded-lg text-muted-foreground outline-none hover:text-foreground focus-visible:ring-3 focus-visible:ring-ring/50"
        >
          <Icon aria-hidden className="size-5" />
        </button>
      </div>
    </FieldShell>
  );
}

/** Points at the fields the API refused. Returns false when the error is not about any field of this form. */
export function showServerErrors<T extends FieldValues>(
  form: UseFormReturn<T>,
  error: unknown,
  fields: readonly Path<T>[],
): boolean {
  if (!(error instanceof ApiError)) return false;
  const refused = fields.filter((field) => error.fields[field]);
  refused.forEach((field, index) =>
    form.setError(
      field,
      { message: "serverRejected" },
      { shouldFocus: index === 0 },
    ),
  );
  return refused.length > 0;
}
