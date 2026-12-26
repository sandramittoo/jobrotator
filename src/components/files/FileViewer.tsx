"use client";

import { Download, FileWarning, LoaderCircle, Minus, Plus } from "lucide-react";
import dynamic from "next/dynamic";
import { useCallback, useEffect, useEffectEvent, useRef, useState, type ReactNode } from "react";
import { Button, buttonClass } from "@/components/ui/Button";
import { Modal } from "@/components/ui/dialog";
import { ApiFailure } from "@/lib/apiClient";
import { downloadName, fileKind, type FileKind } from "@/lib/fileKind";
import type { ViewableFile } from "./FileButton";

// Each reader is large, so only the one this file needs is fetched.
const PdfPages = dynamic(() => import("./PdfPages").then((m) => m.PdfPages), { ssr: false, loading: () => <Opening /> });
const DocxPages = dynamic(() => import("./DocxPages").then((m) => m.DocxPages), { ssr: false, loading: () => <Opening /> });

type State =
  | { status: "loading" }
  | { status: "ready"; file: Blob; kind: FileKind | null; url: string }
  | { status: "failed"; message: string; again: boolean };

/** Page width as a share of what fits. */
const ZOOMS = [0.5, 0.75, 1, 1.25, 1.5, 2, 3];
const FITS = ZOOMS.indexOf(1);

export const DAMAGED = "We could not read this file. It may be damaged. You can still download it.";

/** Shows a PDF, a Word document or a picture in a window on the page, with zoom and a download. */
export function FileViewer({ file, onClose }: { file: ViewableFile; onClose: () => void }) {
  const [state, setState] = useState<State>({ status: "loading" });
  const [attempt, setAttempt] = useState(0);
  const [zoom, setZoom] = useState(FITS);
  /** Why the file itself could not be shown, once it is here. */
  const [unreadable, setUnreadable] = useState("");
  const load = useEffectEvent(() => file.load());

  useEffect(() => {
    let gone = false;
    let url = "";
    load()
      .then(async (blob) => {
        const kind = await fileKind(blob);
        if (gone) return;
        url = URL.createObjectURL(blob);
        setState({ status: "ready", file: blob, kind, url });
      })
      .catch((e: unknown) => {
        if (gone) return;
        const missing = e instanceof ApiFailure && e.status === 404;
        setState({
          status: "failed",
          again: !missing,
          message: missing
            ? "This file is not available. It may have been removed, or it is no longer shared with you."
            : e instanceof Error && e.message
              ? e.message
              : "Something went wrong. Please try again.",
        });
      });
    return () => {
      gone = true;
      if (url) URL.revokeObjectURL(url);
    };
  }, [attempt]);

  // Steady across renders: the readers start again when it changes.
  const fail = useCallback((message = DAMAGED) => setUnreadable(message), []);
  const ready = state.status === "ready" ? state : null;
  const problem = ready && (unreadable || (ready.kind === null ? DAMAGED : ""));
  const scale = ZOOMS[zoom];

  return (
    <Modal
      open
      onClose={onClose}
      title={file.title}
      fill
      className="h-dvh max-h-none w-full max-w-none rounded-none sm:h-[min(94dvh,75rem)] sm:w-[min(100%-3rem,64rem)] sm:rounded-[1rem]"
      actions={
        ready && (
          <>
            {!problem && (
              <div role="group" aria-label="Zoom" className="flex items-center rounded-xl border border-line-strong">
                <ZoomButton label="Zoom out" disabled={zoom === 0} onClick={() => setZoom((z) => Math.max(0, z - 1))}>
                  <Minus aria-hidden className="size-4" />
                </ZoomButton>
                <button
                  type="button"
                  onClick={() => setZoom(FITS)}
                  aria-label={`${scale * 100}% of the window. Fit the page to the window`}
                  className="hidden h-9 w-14 text-sm font-medium text-fg tabular-nums hover:text-ink sm:block"
                >
                  {scale * 100}%
                </button>
                <ZoomButton label="Zoom in" disabled={zoom === ZOOMS.length - 1} onClick={() => setZoom((z) => Math.min(ZOOMS.length - 1, z + 1))}>
                  <Plus aria-hidden className="size-4" />
                </ZoomButton>
              </div>
            )}
            <a
              href={ready.url}
              download={downloadName(file.name ?? file.title, ready.kind, ready.file.type)}
              className={buttonClass("outline", "sm", "max-sm:w-10 max-sm:px-0")}
            >
              <Download aria-hidden className="size-4" />
              <span className="max-sm:sr-only">Download</span>
            </a>
          </>
        )
      }
    >
      <div className="h-full bg-tint">
        {state.status === "loading" ? (
          <Opening />
        ) : state.status === "failed" ? (
          <Problem message={state.message}>
            {state.again && (
              <Button
                size="sm"
                onClick={() => {
                  setState({ status: "loading" });
                  setAttempt((n) => n + 1);
                }}
              >
                Try again
              </Button>
            )}
          </Problem>
        ) : problem ? (
          <Problem message={problem} />
        ) : state.kind === "pdf" ? (
          <PdfPages file={state.file} zoom={scale} onFail={fail} />
        ) : state.kind === "docx" ? (
          <DocxPages file={state.file} title={file.title} zoom={scale} onFail={fail} onClose={onClose} />
        ) : (
          <Picture url={state.url} title={file.title} zoom={scale} onFail={fail} />
        )}
      </div>
    </Modal>
  );
}

function ZoomButton({ label, disabled, onClick, children }: { label: string; disabled: boolean; onClick: () => void; children: ReactNode }) {
  return (
    <button
      type="button"
      aria-label={label}
      disabled={disabled}
      onClick={onClick}
      className="grid size-9 place-items-center rounded-xl text-ink transition-colors hover:bg-ink/5 disabled:text-mute/50"
    >
      {children}
    </button>
  );
}

export function Opening() {
  return (
    <p role="status" className="flex h-full items-center justify-center gap-2.5 text-ink-soft">
      <LoaderCircle aria-hidden className="size-5 animate-spin" />
      Opening the file
    </p>
  );
}

function Problem({ message, children }: { message: string; children?: ReactNode }) {
  return (
    <div role="alert" className="flex h-full flex-col items-center justify-center gap-4 px-6 text-center">
      <span className="grid size-12 place-items-center rounded-full bg-paper text-danger">
        <FileWarning aria-hidden className="size-5" />
      </span>
      <p className="max-w-sm text-fg">{message}</p>
      {children}
    </div>
  );
}

function Picture({ url, title, zoom, onFail }: { url: string; title: string; zoom: number; onFail: () => void }) {
  const ref = useRef<HTMLDivElement>(null);
  return (
    <div ref={ref} tabIndex={0} role="region" aria-label={title} className="flex h-full overflow-auto p-3 outline-none sm:p-6">
      {/* eslint-disable-next-line @next/next/no-img-element -- a private file held in this tab; there is no address to optimise */}
      <img
        src={url}
        alt={title}
        onError={onFail}
        className={zoom <= 1 ? "m-auto max-h-full max-w-full object-contain" : "m-auto max-w-none"}
        style={{ width: zoom === 1 ? undefined : `${zoom * 100}%` }}
      />
    </div>
  );
}
