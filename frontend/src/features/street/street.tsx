import { cn } from "@/lib/utils";
import "./street.css";

export type StreetSigns = Record<
  "salons" | "clinics" | "tutoring" | "courts",
  string
>;

const at = (x: number, y = 0) => `translate(${x} ${y})`;

/** A striped awning with a scalloped edge, the mark of a small shop. */
export function Awning({
  x,
  y,
  width,
  stripes,
  drop = 30,
}: {
  x: number;
  y: number;
  width: number;
  stripes: number;
  drop?: number;
}) {
  const w = width / stripes;
  return (
    <g transform={at(x, y)}>
      {Array.from({ length: stripes }, (_, index) => (
        <path
          key={index}
          d={`M${index * w} 0h${w}v${drop}a${w / 2} ${w / 2} 0 0 1 ${-w} 0z`}
          className={index % 2 ? "st-awning-b" : "st-awning-a"}
        />
      ))}
      <rect
        x={-6}
        y={-8}
        width={width + 12}
        height={12}
        rx={6}
        className="st-ink"
      />
    </g>
  );
}

function Sign({
  x,
  y,
  width,
  children,
}: {
  x: number;
  y: number;
  width: number;
  children: string;
}) {
  return (
    <g transform={at(x, y)}>
      <rect width={width} height={46} rx={10} className="st-ink" />
      <text x={width / 2} y={31} textAnchor="middle" className="st-sign">
        {children}
      </text>
    </g>
  );
}

/** Rolls up when the day starts. */
function Shutter({
  x,
  y,
  width,
  height,
}: {
  x: number;
  y: number;
  width: number;
  height: number;
}) {
  return (
    <g className="st-shutter">
      <rect
        x={x}
        y={y}
        width={width}
        height={height}
        className="st-shutter-face"
      />
      {Array.from({ length: Math.floor(height / 11) }, (_, index) => (
        <rect
          key={index}
          x={x}
          y={y + 8 + index * 11}
          width={width}
          height={2.5}
          className="st-shutter-line"
        />
      ))}
    </g>
  );
}

function Panes({
  x,
  y,
  columns,
  rows,
  gapX = 52,
  gapY = 58,
  lit = 0,
}: {
  x: number;
  y: number;
  columns: number;
  rows: number;
  gapX?: number;
  gapY?: number;
  /** Which windows stay dark at night, so the block looks lived in. */
  lit?: number;
}) {
  return (
    <>
      {Array.from({ length: columns * rows }, (_, index) => (
        <rect
          key={index}
          x={x + (index % columns) * gapX}
          y={y + Math.floor(index / columns) * gapY}
          width={28}
          height={36}
          rx={5}
          className={(index + lit) % 3 === 0 ? "st-glass-off" : "st-glass"}
        />
      ))}
    </>
  );
}

function Tree({ x, size = 1 }: { x: number; size?: number }) {
  return (
    <g transform={`${at(x, 420)} scale(${size})`}>
      <rect x={-5} y={-62} width={10} height={62} rx={4} className="st-trunk" />
      <circle cx={-20} cy={-78} r={27} className="st-leaf-b" />
      <circle cx={20} cy={-82} r={29} className="st-leaf-a" />
      <circle cx={0} cy={-108} r={32} className="st-leaf-a" />
    </g>
  );
}

function Lamp({ x }: { x: number }) {
  return (
    <g transform={at(x, 420)}>
      <path d="M-14 -152h28l46 152h-120z" className="st-beam" />
      <rect x={-3.5} y={-150} width={7} height={150} className="st-ink" />
      <rect x={-17} y={-164} width={34} height={14} rx={7} className="st-ink" />
      <rect x={-12} y={-152} width={24} height={6} rx={3} className="st-bulb" />
    </g>
  );
}

function Salon({ x, sign }: { x: number; sign: string }) {
  return (
    <g transform={at(x)}>
      <rect y={158} width={350} height={262} rx={14} className="st-salon" />
      <rect
        x={-8}
        y={150}
        width={366}
        height={18}
        rx={9}
        className="st-salon-b"
      />
      <Sign x={62} y={184} width={226}>
        {sign}
      </Sign>
      <rect
        x={26}
        y={292}
        width={186}
        height={96}
        rx={8}
        className="st-glass"
      />
      {/* Two mirrors and two chairs behind the glass. */}
      {[72, 158].map((cx) => (
        <g key={cx}>
          <circle cx={cx} cy={324} r={18} className="st-shine" />
          <path
            d={`M${cx - 15} 388v-26a8 8 0 0 1 8-8h14a8 8 0 0 1 8 8v26z`}
            className="st-coral"
          />
        </g>
      ))}
      <rect x={236} y={292} width={84} height={128} rx={8} className="st-ink" />
      <rect
        x={248}
        y={304}
        width={60}
        height={64}
        rx={5}
        className="st-glass"
      />
      <circle cx={304} cy={388} r={5} className="st-sun" />
      <Shutter x={20} y={284} width={306} height={136} />
      <Awning x={8} y={246} width={334} stripes={9} />
      {/* The barber's pole keeps turning while the shop is open. */}
      <g transform={at(-20, 286)}>
        <clipPath id="st-pole">
          <rect width={18} height={78} rx={9} />
        </clipPath>
        <rect width={18} height={78} rx={9} className="st-awning-b" />
        <g clipPath="url(#st-pole)">
          <g className="st-pole">
            {[-1, 0, 1, 2, 3, 4, 5].map((i) => (
              <path
                key={i}
                d={`M-4 ${i * 26 + 16}l26 -16v12l-26 16z`}
                className={i % 2 ? "st-coral" : "st-primary"}
              />
            ))}
          </g>
        </g>
        <rect x={-3} y={-7} width={24} height={10} rx={5} className="st-ink" />
        <rect x={-3} y={75} width={24} height={10} rx={5} className="st-ink" />
      </g>
    </g>
  );
}

function Clinic({ x, sign }: { x: number; sign: string }) {
  return (
    <g transform={at(x)}>
      <rect y={74} width={280} height={346} rx={14} className="st-clinic" />
      <rect
        x={-8}
        y={66}
        width={296}
        height={18}
        rx={9}
        className="st-clinic-b"
      />
      <Panes x={38} y={106} columns={4} rows={1} gapX={59} lit={1} />
      <rect
        x={20}
        y={166}
        width={240}
        height={6}
        rx={3}
        className="st-clinic-b"
      />
      <Sign x={48} y={190} width={184}>
        {sign}
      </Sign>
      <g transform={at(140, 46)}>
        <circle r={30} className="st-paper" />
        <path
          d="M-6 -18h12v12h12v12h-12v12h-12v-12h-12v-12h12z"
          className="st-leaf-a"
        />
      </g>
      <rect x={26} y={280} width={62} height={78} rx={8} className="st-glass" />
      <rect
        x={192}
        y={280}
        width={62}
        height={78}
        rx={8}
        className="st-glass"
      />
      <rect x={102} y={276} width={76} height={144} rx={8} className="st-ink" />
      <rect
        x={110}
        y={286}
        width={28}
        height={134}
        rx={4}
        className="st-glass"
      />
      <rect
        x={142}
        y={286}
        width={28}
        height={134}
        rx={4}
        className="st-glass"
      />
      <Shutter x={96} y={272} width={88} height={148} />
      <rect
        x={84}
        y={258}
        width={112}
        height={16}
        rx={8}
        className="st-leaf-a"
      />
    </g>
  );
}

function Tutoring({ x, sign }: { x: number; sign: string }) {
  return (
    <g transform={at(x)}>
      <path d="M-14 176L172 72a16 16 0 0 1 16 0L374 176z" className="st-roof" />
      <rect y={172} width={360} height={248} className="st-tutor" />
      {/* The school clock. */}
      <circle cx={180} cy={134} r={27} className="st-paper" />
      <path
        d="M180 118v16l11 8"
        className="st-hand"
        fill="none"
        strokeWidth={5}
        strokeLinecap="round"
        strokeLinejoin="round"
      />
      <Sign x={52} y={192} width={256}>
        {sign}
      </Sign>
      {[26, 252].map((wx) => (
        <g key={wx}>
          <rect
            x={wx}
            y={280}
            width={82}
            height={86}
            rx={8}
            className="st-glass"
          />
          {/* Books on the window sill. */}
          <rect
            x={wx + 12}
            y={326}
            width={12}
            height={40}
            className="st-coral"
          />
          <rect
            x={wx + 26}
            y={318}
            width={10}
            height={48}
            className="st-primary"
          />
          <rect
            x={wx + 38}
            y={330}
            width={13}
            height={36}
            className="st-leaf-a"
          />
          <rect
            x={wx + 53}
            y={322}
            width={10}
            height={44}
            className="st-roof"
          />
          <rect
            x={wx - 6}
            y={364}
            width={94}
            height={9}
            rx={4}
            className="st-ink"
          />
        </g>
      ))}
      <path d="M130 420v-94a50 50 0 0 1 100 0v94z" className="st-ink" />
      <path d="M142 420v-92a38 38 0 0 1 76 0v92z" className="st-glass" />
      <Shutter x={128} y={272} width={104} height={148} />
      <path
        d="M118 274h124"
        className="st-hand"
        strokeWidth={9}
        strokeLinecap="round"
      />
    </g>
  );
}

function Court({ x, sign }: { x: number; sign: string }) {
  const mesh = Array.from({ length: 17 }, (_, index) => index);
  return (
    <g transform={at(x)}>
      {[18, 402].map((mast) => (
        <g key={mast} transform={at(mast)}>
          <path
            d={mast < 200 ? "M-20 78L200 420H-10z" : "M20 78L-200 420H10z"}
            className="st-beam"
          />
          <rect x={-5} y={70} width={10} height={350} className="st-ink" />
          <rect
            x={-34}
            y={46}
            width={68}
            height={36}
            rx={8}
            className="st-ink"
          />
          {[-22, 0, 22].map((lx) => (
            <circle key={lx} cx={lx} cy={64} r={8} className="st-bulb" />
          ))}
        </g>
      ))}
      <rect
        x={14}
        y={390}
        width={392}
        height={30}
        rx={6}
        className="st-leaf-a"
      />
      <g className="st-mesh" fill="none" strokeWidth={2.5}>
        {mesh.map((i) => (
          <path key={i} d={`M${26 + i * 23} 238V400`} />
        ))}
        {[238, 266, 294, 322, 350, 378].map((y) => (
          <path key={y} d={`M18 ${y}H402`} />
        ))}
      </g>
      {/* The goal, and a ball that never quite goes in. */}
      <path
        d="M140 412v-92h140v92"
        className="st-goal"
        fill="none"
        strokeWidth={8}
        strokeLinejoin="round"
      />
      <circle cx={318} cy={404} r={14} className="st-paper st-ball" />
      <Sign x={118} y={216} width={184}>
        {sign}
      </Sign>
    </g>
  );
}

function Block({
  x,
  width,
  height,
  lit,
}: {
  x: number;
  width: number;
  height: number;
  lit: number;
}) {
  const columns = Math.floor((width - 20) / 52);
  return (
    <g>
      <rect
        x={x}
        y={420 - height}
        width={width}
        height={height}
        rx={10}
        className="st-block"
      />
      <Panes
        x={x + (width - (columns * 52 - 24)) / 2}
        y={420 - height + 26}
        columns={columns}
        rows={Math.min(3, Math.floor(height / 72))}
        lit={lit}
      />
    </g>
  );
}

/**
 * The street the product serves: four small businesses drawn from plain shapes. Colours come from the `data-tone` of
 * an ancestor ("day" or "night"), so one drawing covers the whole day.
 */
export function Street({
  signs,
  className,
}: {
  signs: StreetSigns;
  className?: string;
}) {
  return (
    <svg
      viewBox="0 0 2400 460"
      preserveAspectRatio="xMidYMax slice"
      aria-hidden
      className={cn("st", className)}
      xmlns="http://www.w3.org/2000/svg"
    >
      <Block x={-10} width={230} height={250} lit={0} />
      <Block x={250} width={190} height={330} lit={1} />
      <Block x={700} width={180} height={372} lit={2} />
      <Block x={1130} width={170} height={330} lit={0} />
      <Block x={1560} width={150} height={290} lit={1} />
      <Block x={1960} width={210} height={318} lit={2} />
      <Block x={2200} width={210} height={236} lit={0} />

      <rect y={418} width={2400} height={42} className="st-ground" />
      <rect y={418} width={2400} height={7} className="st-kerb" />

      <Court x={300} sign={signs.courts} />
      <Salon x={800} sign={signs.salons} />
      <Clinic x={1218} sign={signs.clinics} />
      <Tutoring x={1580} sign={signs.tutoring} />

      <Tree x={250} size={1.05} />
      <Tree x={738} size={0.8} />
      <Lamp x={1184} />
      <Tree x={1536} size={0.95} />
      <Lamp x={1984} />
      <Tree x={2060} size={1.15} />
      <Tree x={2170} size={0.85} />
      <Lamp x={196} />
      <Tree x={90} size={0.95} />
    </svg>
  );
}
