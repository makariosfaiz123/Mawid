/**
 * Loads another page of the site from scratch. Used where the session begins or ends, so that nothing seen by the
 * previous visitor of this browser stays in memory.
 */
export function leaveTo(path: string) {
  const target = `/${document.documentElement.lang}${path}`;
  // eslint-disable-next-line @next/next/no-location-assign-relative-destination -- the full page load is the point
  window.location.assign(target);
}
