import { cn } from "@/lib/utils";

const STRIPES = 12;

/** The scalloped awning of a shop, stretched to any width. */
export function AwningEdge({
  color = "#fb7457",
  className,
}: {
  color?: string;
  className?: string;
}) {
  return (
    <div aria-hidden className={cn("flex drop-shadow-md", className)}>
      {Array.from({ length: STRIPES }, (_, index) => (
        <span
          key={index}
          className="h-full flex-1 rounded-b-full transition-colors duration-500"
          style={{ background: index % 2 ? "#fffaf3" : color }}
        />
      ))}
    </div>
  );
}
