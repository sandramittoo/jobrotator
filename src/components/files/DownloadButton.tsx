"use client";

import { Download } from "lucide-react";
import { useState } from "react";
import { Button } from "@/components/ui/Button";
import { downloadName, fileKind } from "@/lib/fileKind";
import { toastError } from "@/lib/toast";
import { errorText } from "@/lib/useSave";
import type { ViewableFile } from "./FileButton";

/** Saves a file straight to the person's device, without opening it first. */
export function DownloadButton({ file }: { file: ViewableFile }) {
  const [busy, setBusy] = useState(false);

  async function download() {
    setBusy(true);
    try {
      const blob = await file.load();
      const link = document.createElement("a");
      link.href = URL.createObjectURL(blob);
      link.download = downloadName(file.name ?? file.title, await fileKind(blob), blob.type);
      link.click();
      setTimeout(() => URL.revokeObjectURL(link.href), 60_000);
    } catch (e) {
      toastError(errorText(e));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Button size="sm" variant="ghost" busy={busy} aria-label={`Download: ${file.title}`} onClick={download}>
      <Download aria-hidden className="size-3.5" />
      Download
    </Button>
  );
}
