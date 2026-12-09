import catalog from '@/data/hccCatalog.json';
import type { FeatureSlide, Slide, VideoSlide } from '@/services/idleScreenService';

// Same catalog as hcc-portal (tab "Văn bản thường gặp"). scripts/test-idle-screen.cjs
// fails when the copy drifts from hcc-portal/data/catalog.json.
export interface Procedure { id: string; name: string; group: string; url: string; order: number }
export const PROCEDURE_GROUPS: { id: string; name: string }[] = catalog.groups;
export const PROCEDURES: Procedure[] = [...catalog.items].sort((a, b) => a.order - b.order);
const GROUP_NAME = new Map(PROCEDURE_GROUPS.map((g) => [g.id, g.name]));

export type Frame =
  | { key: string; kind: 'qr'; seconds: number; items: Procedure[]; title: string }
  | { key: string; kind: 'video'; slide: VideoSlide & { video_id: string } }
  | { key: string; kind: 'feature'; slide: FeatureSlide };

/**
 * The QR board is a display of what the kiosk offers, not meant for scanning
 * from afar, so every procedure is on one page, ordered by group.
 */
export function boardItems(items: Procedure[]): Procedure[] {
  const rank = new Map(PROCEDURE_GROUPS.map((g, i) => [g.id, i]));
  return [...items].sort((a, b) => (rank.get(a.group) ?? 99) - (rank.get(b.group) ?? 99) || a.order - b.order);
}

/**
 * Even grid for the one-page board: fewest empty cells, then the shape closest to a
 * wide screen (about 1.4 columns per row). 18 → 6×3, 20 → 5×4.
 */
export function boardGrid(n: number): { cols: number; rows: number } {
  if (n <= 3) return { cols: Math.max(1, n), rows: 1 };
  let best = { cols: 3, rows: Math.ceil(n / 3), score: Infinity };
  for (let cols = 3; cols <= 6; cols++) {
    const rows = Math.ceil(n / cols);
    if (rows > 5) continue;
    const score = (cols * rows - n) * 10 + Math.abs(cols - rows * 1.4);
    if (score < best.score) best = { cols, rows, score };
  }
  return { cols: best.cols, rows: best.rows };
}

export function groupName(id: string): string {
  return GROUP_NAME.get(id) ?? 'Khác';
}

export function buildFrames(slides: Slide[], procedures: Procedure[] = PROCEDURES): Frame[] {
  const frames: Frame[] = [];
  for (const slide of slides) {
    if (!slide.enabled) continue;
    if (slide.kind === 'qr') {
      const items = boardItems(procedures.filter((p) => !slide.hidden_procedures.includes(p.id)));
      if (items.length) frames.push({ key: slide.id, kind: 'qr', seconds: slide.seconds, items, title: slide.title });
    } else if (slide.kind === 'video') {
      if (slide.video_id) frames.push({ key: slide.id, kind: 'video', slide: { ...slide, video_id: slide.video_id } });
    } else {
      frames.push({ key: slide.id, kind: 'feature', slide });
    }
  }
  return frames;
}

/** Seconds a frame stays on screen. Infinity = until the video ends. */
export function frameSeconds(frame: Frame): number {
  if (frame.kind === 'qr') return frame.seconds;
  if (frame.kind === 'feature') return frame.slide.seconds;
  return frame.slide.max_seconds > 0 ? frame.slide.max_seconds : Infinity;
}
