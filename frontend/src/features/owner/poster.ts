import { encode } from "uqr";

export const POSTER = { width: 1200, height: 1600 } as const;

const INK = "#1b2d5e";
const STRIPES = 10;

type Poster = {
  name: string;
  call: string;
  link: string;
  awning: string;
  wall: string;
  font: string;
  direction: "rtl" | "ltr";
};

/** Makes the text smaller until it fits on one line, then cuts what still does not. */
function fitText(
  context: CanvasRenderingContext2D,
  text: string,
  font: (size: number) => string,
  { size, min, width }: { size: number; min: number; width: number },
) {
  let current = size;
  context.font = font(current);
  while (current > min && context.measureText(text).width > width) {
    current -= 4;
    context.font = font(current);
  }
  let shown = text;
  while (shown.length > 1 && context.measureText(shown).width > width) {
    shown = `${shown.slice(0, -2).trimEnd()}…`;
  }
  return shown;
}

/**
 * Draws the shop front with its QR code, ready to print and hang on the door. The code itself is always dark on white
 * with a wide quiet zone, whatever the theme, because that is what every camera reads.
 */
export function drawPoster(canvas: HTMLCanvasElement, poster: Poster) {
  const context = canvas.getContext("2d");
  if (!context) return;
  const { width, height } = POSTER;
  canvas.width = width;
  canvas.height = height;
  context.textAlign = "center";
  context.textBaseline = "middle";

  context.fillStyle = poster.wall;
  context.fillRect(0, 0, width, height);

  // The sign
  context.direction = "inherit";
  const bold = (size: number) => `700 ${size}px ${poster.font}`;
  const name = fitText(context, poster.name, bold, {
    size: 84,
    min: 44,
    width: 880,
  });
  const signWidth = Math.max(420, context.measureText(name).width + 140);
  context.fillStyle = INK;
  context.beginPath();
  context.roundRect((width - signWidth) / 2, 90, signWidth, 170, 40);
  context.fill();
  context.fillStyle = "#ffffff";
  context.fillText(name, width / 2, 180);

  // The doorway and the paper with the code
  context.fillStyle = INK;
  context.beginPath();
  context.roundRect(110, 380, width - 220, height, 48);
  context.fill();
  context.fillStyle = "#ffffff";
  context.beginPath();
  context.roundRect(170, 540, width - 340, height, 40);
  context.fill();

  // The awning
  const stripe = (width - 80) / STRIPES;
  for (let index = 0; index < STRIPES; index++) {
    context.fillStyle = index % 2 ? "#fffaf3" : poster.awning;
    const x = 40 + index * stripe;
    context.beginPath();
    context.moveTo(x, 330);
    context.lineTo(x + stripe, 330);
    context.lineTo(x + stripe, 430);
    context.arc(x + stripe / 2, 430, stripe / 2, 0, Math.PI);
    context.closePath();
    context.fill();
  }

  const { data, size } = encode(poster.link, { ecc: "M", border: 0 });
  const cell = Math.floor(640 / size);
  const side = cell * size;
  const left = (width - side) / 2;
  const top = 650;
  context.fillStyle = "#0f1a3a";
  data.forEach((row, y) =>
    row.forEach((isDark, x) => {
      if (isDark) {
        context.fillRect(left + x * cell, top + y * cell, cell, cell);
      }
    }),
  );

  context.fillStyle = INK;
  context.direction = poster.direction;
  const call = fitText(context, poster.call, bold, {
    size: 62,
    min: 36,
    width: 780,
  });
  context.fillText(call, width / 2, top + side + 110);
  context.direction = "ltr";
  const plain = (fontSize: number) => `500 ${fontSize}px ${poster.font}`;
  const link = fitText(
    context,
    poster.link.replace(/^https?:\/\//, ""),
    plain,
    {
      size: 38,
      min: 24,
      width: 780,
    },
  );
  context.fillText(link, width / 2, top + side + 195);
}
