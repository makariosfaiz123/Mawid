/** Same rule as the API: an Egyptian mobile number, with any usual prefix and Arabic or Persian digits. */
export function normalizeEgyptianMobile(input: string): string | null {
  const digits = input
    .replace(/[\u0660-\u0669]/g, (d) => String(d.charCodeAt(0) - 0x0660))
    .replace(/[\u06f0-\u06f9]/g, (d) => String(d.charCodeAt(0) - 0x06f0))
    .replace(/[\s\-()]/g, "");
  const match = /^(?:\+20|0020|20|0)(1[0125]\d{8})$/.exec(digits);
  return match ? `+20${match[1]}` : null;
}
