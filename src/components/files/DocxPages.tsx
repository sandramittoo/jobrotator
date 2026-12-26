"use client";

import { renderAsync } from "docx-preview";
import { useEffect, useEffectEvent, useRef, useState } from "react";
import { plainSymbols } from "@/lib/wordSymbols";
import { Opening } from "./FileViewer";

/** Word's usual fonts, with the nearest one most devices have. Without this they fall back to Times. */
const FONTS = [
  ["Calibri", "Carlito", "Arial", "Helvetica Neue", "Roboto"],
  ["Aptos", "Arial", "Helvetica Neue", "Roboto"],
  ["Calibri Light", "Carlito", "Arial", "Helvetica Neue", "Roboto"],
  ["Cambria", "Caladea", "Georgia", "Times New Roman"],
]
  .flatMap(([family, ...near]) =>
    [false, true].map((bold) => {
      const names = [family, ...near].map((n) => `local("${bold ? `${n} Bold` : n}")`).join(",");
      return `@font-face { font-family: "${family}"; font-weight: ${bold ? 700 : 400}; src: ${names} }`;
    }),
  )
  .join("\n");

/**
 * The page the document is drawn into. Nothing in it can run a script or
 * fetch anything: the file comes from someone else, and it could try either.
 */
const PAGE = `<!doctype html><html lang="en"><head><meta charset="utf-8">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src data:; font-src data:; style-src 'unsafe-inline'">
<style>
  ${FONTS}
  html { background: #e9ebf0 }
  body { margin: 0 }
  .docx-wrapper { background: none !important; padding: 24px !important; box-sizing: border-box; min-width: 100%; width: max-content }
  .docx-wrapper > section.docx { box-shadow: 0 6px 18px -10px rgb(20 26 46 / .2) !important; margin-bottom: 16px !important }
</style></head><body><div id="styles"></div><div id="pages"></div></body></html>`;

/** Room around the page, both sides, as in PAGE. */
const MARGIN = 48;
/** A page is not blown up past this to fill a wide window. */
const LARGEST = 1.15;

/** A Word document, laid out as its pages. */
export function DocxPages({
  file,
  title,
  zoom,
  onFail,
  onClose,
}: {
  file: Blob;
  title: string;
  zoom: number;
  onFail: (message?: string) => void;
  onClose: () => void;
}) {
  const frame = useRef<HTMLIFrameElement>(null);
  const [loaded, setLoaded] = useState(false);
  const [shown, setShown] = useState(false);
  const fit = useEffectEvent(() => {
    const doc = frame.current?.contentDocument;
    const wrapper = doc?.querySelector<HTMLElement>(".docx-wrapper");
    if (!frame.current || !wrapper) return;
    const pages = [...wrapper.querySelectorAll<HTMLElement>("section.docx")];
    wrapper.style.setProperty("zoom", "1");
    const widest = Math.max(1, ...pages.map((p) => p.offsetWidth));
    wrapper.style.setProperty("zoom", String(Math.min(frame.current.clientWidth / (widest + MARGIN), LARGEST) * zoom));
  });
  const close = useEffectEvent(onClose);

  useEffect(() => {
    const doc = frame.current?.contentDocument;
    const styles = doc?.getElementById("styles");
    const pages = doc?.getElementById("pages");
    if (!loaded || !doc || !styles || !pages) return;
    let gone = false;
    renderAsync(file, pages, styles, { renderAltChunks: false, useBase64URL: true, ignoreLastRenderedPageBreak: false })
      .then(() => {
        if (gone) return;
        const words = doc.createTreeWalker(doc.body, NodeFilter.SHOW_TEXT);
        while (words.nextNode()) {
          const node = words.currentNode;
          const plain = plainSymbols(node.nodeValue ?? "");
          if (plain !== node.nodeValue) node.nodeValue = plain;
        }
        for (const a of doc.querySelectorAll("a")) {
          const href = a.getAttribute("href") ?? "";
          if (/^(https?|mailto|tel):/i.test(href)) {
            a.target = "_blank";
            a.rel = "noopener noreferrer nofollow";
          } else if (!href.startsWith("#")) a.removeAttribute("href");
        }
        fit();
        setShown(true);
      })
      .catch(() => {
        if (!gone) onFail();
      });
    // Escape pressed while reading would otherwise stop at the frame.
    const onKey = (e: KeyboardEvent) => e.key === "Escape" && close();
    doc.addEventListener("keydown", onKey);
    return () => {
      gone = true;
      doc.removeEventListener("keydown", onKey);
      styles.replaceChildren();
      pages.replaceChildren();
    };
  }, [loaded, file, onFail]);

  useEffect(() => {
    if (!shown || !frame.current) return;
    fit();
    const sizes = new ResizeObserver(() => fit());
    sizes.observe(frame.current);
    return () => sizes.disconnect();
  }, [shown, zoom]);

  return (
    <div className="relative h-full">
      {!shown && (
        <div className="absolute inset-0">
          <Opening />
        </div>
      )}
      <iframe
        ref={frame}
        title={title}
        srcDoc={PAGE}
        sandbox="allow-same-origin allow-popups allow-popups-to-escape-sandbox"
        onLoad={() => setLoaded(true)}
        className={shown ? "size-full border-0" : "size-full border-0 opacity-0"}
      />
    </div>
  );
}
