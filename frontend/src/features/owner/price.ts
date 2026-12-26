/** Reads a price as people type it, with Arabic digits or separators too. Null when the API would refuse it. */
export function parsePrice(text: string): number | null {
  const latin = text
    .trim()
    .replace(/[\u0660-\u0669]/g, (d) => String(d.charCodeAt(0) - 0x0660))
    .replace(/[\u06f0-\u06f9]/g, (d) => String(d.charCodeAt(0) - 0x06f0))
    .replace("\u066b", ".");
  if (!/^\d{1,6}(?:\.\d{1,2})?$/.test(latin)) return null;
  const price = Number(latin);
  return price <= 100_000 ? price : null;
}
