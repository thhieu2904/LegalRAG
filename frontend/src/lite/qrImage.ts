import QRCode from 'qrcode';

const QUIET = 4;
const WIDTH = 1200;
const MARGIN = 60;

function wrap(context: CanvasRenderingContext2D, text: string, width: number): string[] {
  const lines: string[] = [];
  let line = '';
  for (const word of text.split(/\s+/)) {
    const next = line ? `${line} ${word}` : word;
    if (line && context.measureText(next).width > width) {
      lines.push(line);
      line = word;
    } else line = next;
  }
  return [...lines, line];
}

/** A printable PNG: the code, sharp at any size, with the procedure name underneath. Base64, no prefix. */
export function qrImage(name: string, url: string): string {
  const { modules } = QRCode.create(url, { errorCorrectionLevel: 'M' });
  const span = modules.size + QUIET * 2;
  const unit = Math.floor(WIDTH / span);
  const offset = Math.floor((WIDTH - modules.size * unit) / 2);
  const canvas = document.createElement('canvas');
  const context = canvas.getContext('2d');
  if (!context) throw new Error('Không tạo được ảnh QR.');

  let size = 64;
  let lines: string[];
  do {
    size -= 4;
    context.font = `600 ${size}px "Segoe UI", sans-serif`;
    lines = wrap(context, name, WIDTH - MARGIN * 2);
  } while (size > 32 && (lines.length > 3 || lines.some((line) => context.measureText(line).width > WIDTH - MARGIN * 2)));
  const lineHeight = Math.round(size * 1.3);
  const top = offset + modules.size * unit + QUIET * unit;

  canvas.width = WIDTH;
  canvas.height = top + lines.length * lineHeight + MARGIN;
  context.fillStyle = '#fff';
  context.fillRect(0, 0, canvas.width, canvas.height);
  context.fillStyle = '#000';
  for (let y = 0; y < modules.size; y++) {
    for (let x = 0; x < modules.size; x++) {
      if (modules.get(y, x)) context.fillRect(offset + x * unit, offset + y * unit, unit, unit);
    }
  }
  // Resizing the canvas reset the font.
  context.font = `600 ${size}px "Segoe UI", sans-serif`;
  context.textAlign = 'center';
  context.textBaseline = 'top';
  lines.forEach((line, index) => context.fillText(line, WIDTH / 2, top + index * lineHeight, WIDTH - MARGIN));
  return canvas.toDataURL('image/png').split(',')[1]!;
}
