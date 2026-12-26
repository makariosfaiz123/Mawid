const SHOPS = [
  { colour: "coral", awning: "#fb7457", wall: "#ffdccb" },
  { colour: "green", awning: "#35a37e", wall: "#dcf1e9" },
  { colour: "blue", awning: "#2d57c9", wall: "#d8ebfb" },
  { colour: "amber", awning: "#f0a51d", wall: "#ffebbd" },
] as const;

/** Every shop keeps the same awning colour everywhere, picked by its address. */
export function shopColours(slug: string) {
  const sum = [...slug].reduce((total, char) => total + char.charCodeAt(0), 0);
  return SHOPS[sum % SHOPS.length];
}

export type ShopColour = (typeof SHOPS)[number]["colour"];
