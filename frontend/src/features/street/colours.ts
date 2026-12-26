const SHOPS = [
  { awning: "#fb7457", wall: "#ffdccb" },
  { awning: "#35a37e", wall: "#dcf1e9" },
  { awning: "#2d57c9", wall: "#d8ebfb" },
  { awning: "#f0a51d", wall: "#ffebbd" },
] as const;

/** Every shop keeps the same awning colour everywhere, picked by its address. */
export function shopColours(slug: string) {
  const sum = [...slug].reduce((total, char) => total + char.charCodeAt(0), 0);
  return SHOPS[sum % SHOPS.length];
}
