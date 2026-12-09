import catalog from '@/data/hccCatalog.json';
import type { FeatureSlide, Slide, VideoSlide } from '@/services/idleScreenService';

// Same catalog as hcc-portal (tab "Văn bản thường gặp"). scripts/test-idle-screen.cjs
// fails when the copy drifts from hcc-portal/data/catalog.json.
export interface Procedure { id: string; name: string; group: string; url: string; order: number }
export const PROCEDURE_GROUPS: { id: string; name: string }[] = catalog.groups;
export const PROCEDURES: Procedure[] = [...catalog.items].sort((a, b) => a.order - b.order);
const GROUP_NAME = new Map(PROCEDURE_GROUPS.map((g) => [g.id, g.name]));

/**
 * Most codes one QR page may hold. Tested on a 24" kiosk: 20 codes on one page could
 * not be scanned past 45 cm; group pages of up to 8 scanned at 80 cm.
 */
export const MAX_QR_PER_PAGE = 8;

export type Frame =
  | { key: string; kind: 'qr'; seconds: number; items: Procedure[]; heading: string; page: number; pages: number; title: string }
  | { key: string; kind: 'video'; slide: VideoSlide & { video_id: string } }
  | { key: string; kind: 'feature'; slide: FeatureSlide };

function chunk<T>(items: T[], size: number): T[][] {
  const pages: T[][] = [];
  for (let i = 0; i < items.length; i += size) pages.push(items.slice(i, i + size));
  return pages;
}

/** One page per group (large groups split evenly); small neighbouring groups share a page. */
export function groupPages(items: Procedure[], max = MAX_QR_PER_PAGE): Procedure[][] {
  const pages: Procedure[][] = [];
  const known = new Set(PROCEDURE_GROUPS.map((g) => g.id));
  const groups = [...PROCEDURE_GROUPS.map((g) => g.id), ...new Set(items.map((p) => p.group).filter((g) => !known.has(g)))];
  for (const group of groups) {
    const members = items.filter((p) => p.group === group);
    if (!members.length) continue;
    const last = pages.at(-1);
    if (last && last.length + members.length <= Math.min(6, max)) { last.push(...members); continue; }
    const parts = Math.ceil(members.length / max);
    pages.push(...chunk(members, Math.ceil(members.length / parts)));
  }
  return pages;
}

export function groupName(id: string): string {
  return GROUP_NAME.get(id) ?? 'Khác';
}

export function buildFrames(slides: Slide[], procedures: Procedure[] = PROCEDURES): Frame[] {
  const frames: Frame[] = [];
  for (const slide of slides) {
    if (!slide.enabled) continue;
    if (slide.kind === 'qr') {
      const visible = procedures.filter((p) => !slide.hidden_procedures.includes(p.id));
      const pages = groupPages(visible);
      pages.forEach((items, i) => {
        frames.push({
          key: `${slide.id}-${i}`, kind: 'qr', seconds: slide.seconds, items, title: slide.title,
          heading: [...new Set(items.map((p) => groupName(p.group)))].join(' · '), page: i + 1, pages: pages.length,
        });
      });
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
