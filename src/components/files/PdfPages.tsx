"use client";

import {
  getDocument,
  GlobalWorkerOptions,
  PasswordException,
  TextLayer,
  type PDFDocumentProxy,
  type PDFPageProxy,
} from "pdfjs-dist/legacy/build/pdf.mjs";
import { useEffect, useMemo, useRef, useState } from "react";
import { Opening } from "./FileViewer";
import "./pdf.css";

GlobalWorkerOptions.workerSrc = new URL("pdfjs-dist/legacy/build/pdf.worker.min.mjs", import.meta.url).toString();

/** Decoders for the two picture formats office scanners use, fetched only when a page has one. Without them it would be blank. */
const DECODERS: Record<string, string> = {
  "jbig2.wasm": new URL("pdfjs-dist/wasm/jbig2.wasm", import.meta.url).toString(),
  "openjpeg.wasm": new URL("pdfjs-dist/wasm/openjpeg.wasm", import.meta.url).toString(),
};

class Decoders {
  async fetch({ filename }: { kind: string; filename: string }) {
    const url = DECODERS[filename];
    const res = url ? await fetch(url) : null;
    if (!res?.ok) throw new Error(`${filename} is not available.`);
    return new Uint8Array(await res.arrayBuffer());
  }
}

/** The widest a page is drawn when it fits the window, in CSS pixels. */
const COMFORTABLE = 900;
/** Beyond this many pixels phones refuse to draw. */
const MOST_PIXELS = 16_000_000;

/** Every page of a PDF, one under the other, each drawn as it comes near. */
export function PdfPages({ file, zoom, onFail }: { file: Blob; zoom: number; onFail: (message?: string) => void }) {
  const [pages, setPages] = useState<PDFPageProxy[] | null>(null);
  const [room, setRoom] = useState(0);
  const scroller = useRef<HTMLDivElement>(null);

  useEffect(() => {
    let gone = false;
    let task: ReturnType<typeof getDocument> | null = null;
    async function read() {
      const data = new Uint8Array(await file.arrayBuffer());
      if (gone) return;
      task = getDocument({ data, BinaryDataFactory: Decoders, useWorkerFetch: false, disableWorkerRendering: true });
      const pdf: PDFDocumentProxy = await task.promise;
      const all = await Promise.all(Array.from({ length: pdf.numPages }, (_, i) => pdf.getPage(i + 1)));
      if (!gone) setPages(all);
    }
    read().catch((e: unknown) => {
      if (!gone) onFail(e instanceof PasswordException ? "This PDF is locked with a password. Download it and open it with the password." : undefined);
    });
    return () => {
      gone = true;
      void task?.destroy();
    };
  }, [file, onFail]);

  useEffect(() => {
    const el = scroller.current;
    if (!el) return;
    const sizes = new ResizeObserver(() => {
      const style = getComputedStyle(el);
      setRoom(el.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight));
    });
    sizes.observe(el);
    return () => sizes.disconnect();
  }, []);

  const width = Math.min(room, COMFORTABLE) * zoom;
  return (
    <div ref={scroller} tabIndex={0} role="region" aria-label="The document" className="h-full overflow-auto p-3 outline-none sm:p-6">
      {pages && width > 0 ? (
        <div className="mx-auto flex w-fit flex-col gap-4">
          {pages.map((page, i) => (
            <PdfPage key={page.pageNumber} page={page} width={width} label={`Page ${i + 1} of ${pages.length}`} />
          ))}
        </div>
      ) : (
        <Opening />
      )}
    </div>
  );
}

type PageLink = { url: string; left: number; top: number; width: number; height: number };

function PdfPage({ page, width, label }: { page: PDFPageProxy; width: number; label: string }) {
  const box = useRef<HTMLDivElement>(null);
  const picture = useRef<HTMLDivElement>(null);
  const text = useRef<HTMLDivElement>(null);
  const [near, setNear] = useState(false);
  const [failed, setFailed] = useState(false);
  const [links, setLinks] = useState<PageLink[]>([]);
  const base = useMemo(() => page.getViewport({ scale: 1 }), [page]);
  const scale = width / base.width;

  useEffect(() => {
    const seen = new IntersectionObserver(([e]) => e.isIntersecting && setNear(true), { rootMargin: "800px" });
    if (box.current) seen.observe(box.current);
    return () => seen.disconnect();
  }, []);

  // Drawn on a fresh canvas and swapped in when done, so the page never blinks while zooming.
  useEffect(() => {
    if (!near) return;
    const sharpest = Math.sqrt(MOST_PIXELS / (base.width * base.height));
    const viewport = page.getViewport({ scale: Math.min(scale * Math.min(window.devicePixelRatio || 1, 2), sharpest) });
    const canvas = document.createElement("canvas");
    canvas.width = Math.floor(viewport.width);
    canvas.height = Math.floor(viewport.height);
    canvas.className = "block size-full";
    let gone = false;
    const task = page.render({ canvas, viewport });
    task.promise.then(
      () => !gone && picture.current?.replaceChildren(canvas),
      () => !gone && setFailed(true),
    );
    return () => {
      gone = true;
      task.cancel();
    };
  }, [near, page, base, scale]);

  // The text and links scale with the page on their own, so they are made once.
  useEffect(() => {
    const el = text.current;
    if (!near || !el) return;
    let gone = false;
    const layer = new TextLayer({ textContentSource: page.streamTextContent(), container: el, viewport: base });
    layer.render().catch(() => {});
    page.getAnnotations({ intent: "display" }).then(
      (all: { subtype?: string; url?: string; rect: number[] }[]) => {
        if (gone) return;
        setLinks(
          all.flatMap((a) => {
            if (a.subtype !== "Link" || !a.url || !/^(https?|mailto|tel):/i.test(a.url)) return [];
            const [x1, y1] = base.convertToViewportPoint(a.rect[0], a.rect[1]);
            const [x2, y2] = base.convertToViewportPoint(a.rect[2], a.rect[3]);
            return [
              {
                url: a.url,
                left: Math.min(x1, x2) / base.width,
                top: Math.min(y1, y2) / base.height,
                width: Math.abs(x2 - x1) / base.width,
                height: Math.abs(y2 - y1) / base.height,
              },
            ];
          }),
        );
      },
      () => {},
    );
    return () => {
      gone = true;
      layer.cancel();
      el.replaceChildren();
    };
  }, [near, page, base]);

  const share = (n: number) => `${n * 100}%`;
  return (
    <div
      ref={box}
      role="group"
      aria-label={label}
      className="relative bg-white shadow-soft"
      style={{ width, height: (width * base.height) / base.width, "--total-scale-factor": scale } as React.CSSProperties}
    >
      <div ref={picture} aria-hidden className="absolute inset-0" />
      {failed && (
        <p role="alert" className="absolute inset-x-6 top-6 text-center text-ink-soft">
          We could not draw this page. Download the file to see it.
        </p>
      )}
      <div ref={text} className="pdf-text" />
      {links.map((l, i) => (
        <a
          key={i}
          href={l.url}
          target="_blank"
          rel="noopener noreferrer nofollow"
          aria-label={l.url.replace(/^(mailto|tel):/i, "")}
          className="absolute rounded-sm hover:bg-ink/10"
          style={{ left: share(l.left), top: share(l.top), width: share(l.width), height: share(l.height) }}
        />
      ))}
    </div>
  );
}
