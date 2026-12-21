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
