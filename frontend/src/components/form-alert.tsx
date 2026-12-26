import type { ReactNode } from "react";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { cn } from "@/lib/utils";

export function FormAlert({
  tone = "error",
  children,
}: {
  tone?: "error" | "info";
  children: ReactNode;
}) {
  return (
    <Alert
      variant={tone === "error" ? "destructive" : "default"}
      className={cn(tone === "info" && "bg-tint text-tint-foreground")}
    >
      <AlertDescription className="text-base text-current">
        {children}
      </AlertDescription>
    </Alert>
  );
}
