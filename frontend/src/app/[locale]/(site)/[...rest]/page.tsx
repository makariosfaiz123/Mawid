import { notFound } from "next/navigation";

/** Unknown addresses inside a language get that language's own "not found" page. */
export default function UnknownPage() {
  notFound();
}
