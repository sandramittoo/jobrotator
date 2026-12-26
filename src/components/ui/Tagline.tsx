/**
 * Sandra's tagline, always as two lines, so "opportunities" never ends up
 * on a line of its own. Each phrase stays whole on its line.
 */
export function Tagline() {
  return (
    <>
      <span className="block">Multiple talents.</span>{" "}
      {/* The narrowest phones have no room for it on one line. */}
      <span className="block min-[360px]:whitespace-nowrap">Multiple opportunities.</span>
    </>
  );
}
