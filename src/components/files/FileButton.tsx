"use client";

import { FileText } from "lucide-react";
import dynamic from "next/dynamic";
import { useState, type ReactNode } from "react";
import { createPortal } from "react-dom";
import { Button } from "@/components/ui/Button";

// The viewer only loads once someone opens a file.
const FileViewer = dynamic(() => import("./FileViewer").then((m) => m.FileViewer), { ssr: false });

/** A file to look at: what the window says at the top, what a download is called, and how to get it. */
export type ViewableFile = {
  /** "Ana's resume" */
  title: string;
  /** The download's name. The title when left out; the right ending is added. */
  name?: string;
  load: () => Promise<Blob>;
};

/** Opens a file in a window on this page. Give `render` for anything other than the usual small button. */
export function FileButton({
  file,
  children = "View",
  render,
}: {
  file: ViewableFile;
  children?: ReactNode;
  render?: (open: () => void) => ReactNode;
}) {
  const [open, setOpen] = useState(false);
  return (
    <>
      {render ? (
        render(() => setOpen(true))
      ) : (
        <Button
          size="sm"
          variant="outline"
          aria-haspopup="dialog"
          aria-label={`${typeof children === "string" ? children : "View"}: ${file.title}`}
          onClick={() => setOpen(true)}
        >
          <FileText aria-hidden className="size-3.5" />
          {children}
        </Button>
      )}
      {/* At the end of the page: the button can be inside a paragraph or a table, where a dialog is not allowed. */}
      {open && createPortal(<FileViewer file={file} onClose={() => setOpen(false)} />, document.body)}
    </>
  );
}
