import { useMemo } from 'react';
import QRCode from 'qrcode';

const QUIET = 4;

interface Props {
  text: string;
  /** Largest width and height allowed, in CSS pixels. */
  maxSize: number;
  label: string;
}

export function QrCode({ text, maxSize, label }: Props) {
  const { path, span } = useMemo(() => {
    const qr = QRCode.create(text, { errorCorrectionLevel: 'M' });
    const n = qr.modules.size;
    let d = '';
    for (let y = 0; y < n; y++) {
      for (let x = 0; x < n; x++) {
        if (qr.modules.get(y, x)) d += `M${x + QUIET} ${y + QUIET}h1v1h-1z`;
      }
    }
    return { path: d, span: n + QUIET * 2 };
  }, [text]);

  // Whole screen pixels per module are sharpest, but only when that does not shrink the code much.
  const ratio = window.devicePixelRatio || 1;
  const modulePixels = (maxSize * ratio) / span;
  const whole = Math.floor(modulePixels);
  const size = whole >= 0.85 * modulePixels ? (whole * span) / ratio : Math.floor(maxSize);
  return (
    <svg data-module-px={size / span} width={size} height={size} viewBox={`0 0 ${span} ${span}`} role="img" aria-label={label} shapeRendering="crispEdges">
      <rect width={span} height={span} fill="#fff" />
      <path d={path} fill="#111827" />
    </svg>
  );
}
