import type { ComponentProps } from "react";
import { Button } from "@/components/ui/button";
import { Spinner } from "@/components/ui/spinner";

/** A button that says what is happening while its action runs, and cannot start it twice. */
export function SubmitButton({
  pending,
  pendingLabel,
  children,
  disabled,
  ...props
}: ComponentProps<typeof Button> & { pending: boolean; pendingLabel: string }) {
  return (
    <Button type="submit" {...props} disabled={disabled || pending}>
      {pending && <Spinner aria-hidden data-icon="inline-start" />}
      {pending ? pendingLabel : children}
    </Button>
  );
}
