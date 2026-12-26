/** A shop awning over a calendar page, with the sun as the day that is booked. */
export function BrandMark({ className }: { className?: string }) {
  return (
    <svg
      viewBox="0 0 40 40"
      aria-hidden
      className={className}
      xmlns="http://www.w3.org/2000/svg"
    >
      <rect x="5" y="9" width="30" height="27" rx="7" fill="#1f3fa8" />
      <circle cx="20" cy="26" r="5.6" fill="#ffbe3d" />
      <path d="M4 5h8v10a4 4 0 0 1-8 0z" fill="#fb7457" />
      <path d="M12 5h8v10a4 4 0 0 1-8 0z" fill="#fff" />
      <path d="M20 5h8v10a4 4 0 0 1-8 0z" fill="#fb7457" />
      <path d="M28 5h8v10a4 4 0 0 1-8 0z" fill="#fff" />
      <rect x="3" y="3" width="34" height="4.5" rx="2.25" fill="#fb7457" />
    </svg>
  );
}
