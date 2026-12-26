import QRCode from "qrcode";
import { useMemo } from "react";

/**
 * A QR code drawn as one SVG path, so it stays sharp at any size and prints
 * cleanly. Medium error correction survives a scuffed phone screen or a
 * creased printout. The quiet zone is part of the image: scanners need it.
 */
export function QrCode({ value, label, className }: { value: string; label: string; className?: string }) {
  const { size, path } = useMemo(() => {
    const { modules } = QRCode.create(value, { errorCorrectionLevel: "M" });
    let d = "";
    for (let y = 0; y < modules.size; y++)
      for (let x = 0; x < modules.size; x++) if (modules.get(x, y)) d += `M${x + QUIET} ${y + QUIET}h1v1h-1z`;
    return { size: modules.size + QUIET * 2, path: d };
  }, [value]);

  return (
    <svg viewBox={`0 0 ${size} ${size}`} role="img" aria-label={label} className={className} shapeRendering="crispEdges">
      <rect width={size} height={size} fill="#fff" />
      <path d={path} fill="#0b1b3a" />
    </svg>
  );
}

const QUIET = 2;

/** Downloads a drawn code as a PNG big enough to print on a resume or a badge. */
export function saveQrCode(svg: SVGSVGElement | null | undefined) {
  if (!svg) return;
  const side = 1024;
  const copy = svg.cloneNode(true) as SVGSVGElement;
  copy.setAttribute("xmlns", "http://www.w3.org/2000/svg");
  copy.setAttribute("width", String(side));
  copy.setAttribute("height", String(side));
  const image = new Image();
  image.onload = () => {
    const canvas = document.createElement("canvas");
    canvas.width = canvas.height = side;
    canvas.getContext("2d")!.drawImage(image, 0, 0, side, side);
    const link = document.createElement("a");
    link.download = "job-rotator-card.png";
    link.href = canvas.toDataURL("image/png");
    link.click();
  };
  image.src = `data:image/svg+xml;charset=utf-8,${encodeURIComponent(new XMLSerializer().serializeToString(copy))}`;
}
