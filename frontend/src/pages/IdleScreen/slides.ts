import catalog from '@/data/hccCatalog.json';
import type { FeatureSlide, IdleConfig, Procedure, ProcedureGroup, Slide, VideoSlide } from '@/services/idleScreenService';

export const PROCEDURE_GROUPS = catalog.groups as { id: ProcedureGroup; name: string }[];
export const PROCEDURES: Procedure[] = [...catalog.items].sort((a, b) => a.order - b.order)
  .map(({ id, name, group, url }, index) => ({ id, name, group: group as ProcedureGroup, url, selected: index < 18, custom: false }));

export function selectedProcedures(config: Pick<IdleConfig, 'procedures'> | null): Procedure[] {
  return (config?.procedures ?? PROCEDURES).filter((procedure) => procedure.selected);
}

export function procedureUrl(value: string): URL | null {
  const input = value.trim();
  const authority = input.split('/')[2];
  if (!authority || /[@%]/.test(authority)) return null;
  if (new TextEncoder().encode(input).length > 2000 || !/^https:\/\//i.test(input) || /[\s\\\p{Cc}]/u.test(input)) return null;
  try {
    const url = new URL(input);
    const host = url.hostname.replace(/\.$/, '');
    const labels = host.split('.');
    if (url.port === '0' || labels.length < 2 || host.length > 253 ||
        /^\d+$/.test(labels[labels.length - 1]!) ||
        labels.some((label) => !/^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?$/i.test(label))) return null;
    return url;
  } catch {
    return null;
  }
}

export function isOfficialUrl(value: string): boolean {
  const host = procedureUrl(value)?.hostname.replace(/\.$/, '');
  return host === 'dichvucong.gov.vn' || !!host?.endsWith('.dichvucong.gov.vn');
}

export type Frame =
  | { key: string; kind: 'qr'; seconds: number; items: Procedure[]; title: string }
  | { key: string; kind: 'video'; slide: VideoSlide & { video_id: string }; title: string }
  | { key: string; kind: 'feature'; slide: FeatureSlide; title: string };

export function buildFrames(config: Pick<IdleConfig, 'slides' | 'procedures'>): Frame[] {
  const items = selectedProcedures(config);
  const frames: Frame[] = [];
  for (const slide of config.slides) {
    if (!slide.enabled) continue;
    const base = { key: slide.id, title: slide.title };
    if (slide.kind === 'qr') {
      frames.push({ ...base, kind: 'qr', seconds: slide.seconds, items });
    } else if (slide.kind === 'video') {
      if (slide.video_id) frames.push({ ...base, kind: 'video', slide: { ...slide, video_id: slide.video_id } });
    } else {
      frames.push({ ...base, kind: 'feature', slide });
    }
  }
  return frames;
}

export const FALLBACK_QR: Slide = { id: 'qr', kind: 'qr', enabled: true, title: 'Bảng QR', seconds: 30 };

export function clockText(nextTitle: string, duration: number, elapsed: number): string {
  const remaining = Number.isFinite(duration) && duration > 0 ? ` · ${Math.max(0, Math.ceil(duration - elapsed))} giây` : '';
  return `Tiếp theo: ${nextTitle}${remaining}`;
}

export function boardLayout(count: number, width: number, height: number, portrait: boolean) {
  const gap = Math.min(16, Math.max(2, Math.floor(Math.min(width, height) / (count > 40 ? 150 : 65))));
  const fixed = count === 18 ? (portrait ? 3 : 6) : 0;
  let best = { cols: 1, rows: Math.max(1, count), font: 1, qr: -Infinity, labelHeight: 3, gap };
  for (let cols = fixed || 1; cols <= (fixed || count); cols++) {
    const rows = Math.ceil(count / cols);
    const w = (width - (cols - 1) * gap) / cols;
    const h = (height - (rows - 1) * gap) / rows;
    const font = Math.max(1, Math.min(22, Math.floor(Math.min(w, h) / 10)));
    const labelHeight = Math.ceil(font * 2.4);
    const qr = Math.floor(Math.min(w - 10, h - labelHeight - 10));
    if (qr > best.qr) best = { cols, rows, font, qr, labelHeight, gap };
  }
  return best;
}
