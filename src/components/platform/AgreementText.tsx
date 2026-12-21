/**
 * The member agreement as staff write it: a line starting "## " is a heading,
 * lines starting "- " are bullet points, and other lines run together into
 * paragraphs, which a blank line ends. Plain text otherwise, so nothing in the
 * agreement can inject markup.
 */
export function AgreementText({ body }: { body: string }) {
  return (
    <div className="flex flex-col gap-3 text-[0.9375rem] leading-relaxed text-ink-soft">
      {parse(body).map((block, i) =>
        block.kind === "heading" ? (
          <h3 key={i} className="mt-2 font-display text-lg font-bold tracking-[-0.02em] text-fg first:mt-0">
            {block.text}
          </h3>
        ) : block.kind === "list" ? (
          <ul key={i} className="flex list-disc flex-col gap-1.5 pl-5 marker:text-mute">
            {block.items.map((item, j) => (
              <li key={j}>{item}</li>
            ))}
          </ul>
        ) : (
          <p key={i}>{block.text}</p>
        ),
      )}
    </div>
  );
}

type Block = { kind: "heading"; text: string } | { kind: "list"; items: string[] } | { kind: "paragraph"; text: string };

export function parse(body: string): Block[] {
  const blocks: Block[] = [];
  let open: Block | null = null;
  for (const raw of body.replace(/\r\n/g, "\n").split("\n")) {
    const line = raw.trim();
    if (!line) {
      open = null;
    } else if (line.startsWith("## ")) {
      blocks.push({ kind: "heading", text: line.slice(3).trim() });
      open = null;
    } else if (line.startsWith("- ")) {
      if (open?.kind !== "list") blocks.push((open = { kind: "list", items: [] }));
      open.items.push(line.slice(2).trim());
    } else if (open?.kind === "paragraph") {
      open.text += ` ${line}`;
    } else {
      blocks.push((open = { kind: "paragraph", text: line }));
    }
  }
  return blocks;
}
