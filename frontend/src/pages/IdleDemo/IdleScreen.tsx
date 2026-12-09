import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react';
import type { KeyboardEvent as ReactKeyboardEvent, PointerEvent as ReactPointerEvent } from 'react';
import { BookOpen, ChevronLeft, ChevronRight, FileSearch, Hand, Landmark, MessageSquareText, Mic, PenLine, Smartphone } from 'lucide-react';
import { PROCEDURE_GROUPS, PROCEDURES } from './procedures';
import type { Procedure } from './procedures';
import type { FeatureSlide, IdleConfig, QrLayout, Slide } from './idleConfig';
import { getVideo } from './idleConfig';
import { QrCode } from './QrCode';
import styles from './IdleScreen.module.css';

type Frame =
  | { key: string; kind: 'qr'; layout: QrLayout; seconds: number; items: Procedure[]; heading: string; page: number; pages: number }
  | { key: string; kind: 'video'; slide: Extract<Slide, { kind: 'video' }> }
  | { key: string; kind: 'feature'; slide: FeatureSlide };

const GROUP_NAME = new Map(PROCEDURE_GROUPS.map((g) => [g.id, g.name]));
const MAX_PER_GROUP_PAGE = 6;

/** One page per group; consecutive small groups share a page while they fit. */
function groupPages(items: Procedure[]): Procedure[][] {
  const pages: Procedure[][] = [];
  for (const group of PROCEDURE_GROUPS) {
    const members = items.filter((p) => p.group === group.id);
    if (!members.length) continue;
    const last = pages.at(-1);
    if (last && last.length + members.length <= MAX_PER_GROUP_PAGE) last.push(...members);
    else pages.push(members);
  }
  return pages;
}

function buildFrames(slides: Slide[]): Frame[] {
  const frames: Frame[] = [];
  for (const slide of slides) {
    if (!slide.enabled) continue;
    if (slide.kind === 'qr') {
      const visible = PROCEDURES.filter((p) => !slide.hiddenProcedures.includes(p.id));
      if (!visible.length) continue;
      const pages = slide.layout === 'groups' ? groupPages(visible) : [visible];
      pages.forEach((items, i) => {
        const names = [...new Set(items.map((p) => GROUP_NAME.get(p.group) ?? ''))];
        frames.push({
          key: `${slide.id}-${i}`, kind: 'qr', layout: slide.layout, seconds: slide.seconds, items,
          heading: slide.layout === 'groups' ? names.join(' · ') : 'Tất cả thủ tục', page: i + 1, pages: pages.length,
        });
      });
    } else if (slide.kind === 'video') {
      if (slide.videoId) frames.push({ key: slide.id, kind: 'video', slide });
    } else {
      frames.push({ key: slide.id, kind: 'feature', slide });
    }
  }
  return frames;
}

function frameSeconds(frame: Frame): number {
  if (frame.kind === 'qr') return frame.seconds;
  if (frame.kind === 'feature') return frame.slide.seconds;
  return frame.slide.maxSeconds > 0 ? frame.slide.maxSeconds : Infinity;
}

interface Props {
  config: IdleConfig;
  /** Kiosk mode: called after the second, deliberate tap. */
  onExit?: () => void;
  /** Admin preview: arrows to move between slides, taps do nothing. */
  preview?: boolean;
  /** Standalone HTML build: screenshots used in place of live pages (previewPath -> image URL). */
  previewImages?: Record<string, string>;
}

const TICK = 250;

export function IdleScreen({ config, onExit, preview = false, previewImages }: Props) {
  const frames = useMemo(() => buildFrames(config.slides), [config.slides]);
  const [index, setIndex] = useState(0);
  const [elapsed, setElapsed] = useState(0);
  const [hintLeft, setHintLeft] = useState(0);
  const [videoLength, setVideoLength] = useState(0);
  const [cycle, setCycle] = useState(0);
  const hint = hintLeft > 0;
  const frame = frames.length ? frames[index % frames.length] : undefined;
  const duration = frame ? (frame.kind === 'video' && !Number.isFinite(frameSeconds(frame)) ? videoLength : frameSeconds(frame)) : 0;

  const go = useCallback((step: number) => {
    setElapsed(0);
    setVideoLength(0);
    setCycle((c) => c + 1);
    setIndex((i) => (frames.length ? (i + step + frames.length) % frames.length : 0));
  }, [frames.length]);

  // Slide clock. Paused while the "tap again" bar is up so a person scanning keeps the page.
  useEffect(() => {
    // Video frames take their clock from the player instead.
    if (!frame || hint || frame.kind === 'video') return;
    const timer = window.setInterval(() => setElapsed((e) => e + TICK / 1000), TICK);
    return () => window.clearInterval(timer);
  }, [frame, hint]);

  useEffect(() => {
    if (!frame) return;
    const limit = frameSeconds(frame);
    if (Number.isFinite(limit) && elapsed >= limit) go(1);
  }, [elapsed, frame, go]);

  useEffect(() => {
    if (!hint) return;
    const timer = window.setTimeout(() => setHintLeft((s) => s - 1), 1000);
    return () => window.clearTimeout(timer);
  }, [hint, hintLeft]);

  const showHint = () => setHintLeft(config.hintSeconds);

  const onPointerDown = (event: ReactPointerEvent) => {
    if (preview) return;
    if ((event.target as HTMLElement).closest('[data-idle-start]')) return;
    showHint();
  };

  const onKeyDown = (event: ReactKeyboardEvent) => {
    if (preview) return;
    if (hint && (event.key === 'Enter' || event.key === ' ')) {
      event.preventDefault();
      onExit?.();
      return;
    }
    showHint();
  };

  const rootRef = useRef<HTMLDivElement>(null);
  useEffect(() => { if (!preview) rootRef.current?.focus(); }, [preview]);

  return (
    <div
      ref={rootRef}
      className={`${styles.root} ${preview ? styles.preview : ''}`}
      onPointerDown={onPointerDown}
      onKeyDown={onKeyDown}
      tabIndex={-1}
      role="region"
      aria-label="Màn chờ"
    >
      <div className={styles.progress} aria-hidden="true">
        <div className={styles.progressFill} style={{ width: duration > 0 ? `${Math.min(100, (elapsed / duration) * 100)}%` : '0%' }} />
      </div>

      {!frame && <div className={styles.empty}>Chưa có slide nào được bật.</div>}
      {frame?.kind === 'qr' && <QrFrame frame={frame} />}
      {frame?.kind === 'video' && (
        <VideoFrame
          key={`${frame.key}-${cycle}`}
          videoId={frame.slide.videoId!}
          title={frame.slide.title}
          sound={frame.slide.sound}
          paused={hint}
          onTime={(t, d) => { setElapsed(t); setVideoLength(d); }}
          onEnded={() => go(1)}
        />
      )}
      {frame?.kind === 'feature' && <FeatureFrame key={`${frame.key}-${cycle}`} slide={frame.slide} image={previewImages?.[frame.slide.previewPath]} />}

      <footer className={`${styles.footer} ${frame?.kind === 'video' ? styles.footerDark : ''}`}>
        <span className={styles.footerNote}>{frame?.kind === 'qr' ? `${frame.items.length} thủ tục · trang ${frame.page}/${frame.pages}` : ''}</span>
        <div className={styles.dots} aria-label={`Slide ${index + 1} trên ${frames.length}`}>
          {preview && <button type="button" className={styles.navButton} aria-label="Slide trước" onClick={() => go(-1)}><ChevronLeft size={22} /></button>}
          {frames.map((f, i) => <span key={f.key} className={i === index ? styles.dotActive : styles.dot} />)}
          {preview && <button type="button" className={styles.navButton} aria-label="Slide sau" onClick={() => go(1)}><ChevronRight size={22} /></button>}
        </div>
        <span className={styles.footerNote}>Chạm màn hình để bắt đầu sử dụng</span>
      </footer>

      {hint && (
        <button type="button" data-idle-start className={styles.hintBar} onClick={() => onExit?.()}>
          <Hand size={44} aria-hidden="true" />
          <span className={styles.hintText}>
            <strong>Chạm vào đây để bắt đầu sử dụng</strong>
            <span>Màn hình đang dừng lại để bạn quét mã. Không chạm thì sẽ tiếp tục sau {hintLeft} giây.</span>
          </span>
          <span className={styles.hintCount} aria-hidden="true">{hintLeft}</span>
        </button>
      )}
    </div>
  );
}

function QrFrame({ frame }: { frame: Extract<Frame, { kind: 'qr' }> }) {
  const gridRef = useRef<HTMLDivElement>(null);
  const [box, setBox] = useState({ w: 0, h: 0 });
  const n = frame.items.length;
  const cols = frame.layout === 'all' ? 5 : n <= 3 ? n : n <= 6 ? 3 : n <= 8 ? 4 : 5;
  const rows = Math.ceil(n / cols);

  useLayoutEffect(() => {
    const el = gridRef.current;
    if (!el) return;
    const observer = new ResizeObserver(([entry]) => { if (entry) setBox({ w: entry.contentRect.width, h: entry.contentRect.height }); });
    observer.observe(el);
    return () => observer.disconnect();
  }, []);

  const gap = 20;
  const cellW = (box.w - gap * (cols - 1)) / cols;
  const cellH = (box.h - gap * (rows - 1)) / rows;
  // Card padding 16 each side; in group pages the name sits under the code (about 64 px).
  const qrMax = frame.layout === 'all' ? Math.min(cellH - 24, cellW * 0.5) : Math.min(cellW - 32, cellH - 32 - 64);

  return (
    <section className={styles.qrFrame}>
      <header className={styles.qrHeader}>
        <img src="/LOGO_HCC.jpg" alt="" className={styles.logo} />
        <div className={styles.brand}>
          <span className={styles.eyebrow}>Trung tâm Phục vụ hành chính công · Xã Long Phú</span>
          <h1 className={styles.title}>Thủ tục thường gặp <span className={styles.groupPill}>{frame.heading}</span></h1>
        </div>
        <div className={styles.scanTip}>
          <Smartphone size={34} aria-hidden="true" />
          <span>Mở camera điện thoại, quét mã để xem hướng dẫn và nộp hồ sơ</span>
        </div>
      </header>
      <div
        ref={gridRef}
        className={frame.layout === 'all' ? styles.qrGridAll : styles.qrGrid}
        style={{ gridTemplateColumns: `repeat(${cols}, minmax(0, 1fr))`, gridTemplateRows: `repeat(${rows}, minmax(0, 1fr))`, gap }}
      >
        {box.w > 0 && frame.items.map((p) => (
          <div key={p.id} className={frame.layout === 'all' ? styles.qrCardRow : styles.qrCard}>
            <QrCode text={p.url} maxSize={qrMax} label={`Mã QR thủ tục ${p.name}`} />
            <div className={styles.qrName}>
              {frame.layout === 'all' && <span className={styles.qrGroup}>{GROUP_NAME.get(p.group)}</span>}
              <span>{p.name}</span>
            </div>
          </div>
        ))}
      </div>
    </section>
  );
}

interface VideoProps {
  videoId: string;
  title: string;
  sound: boolean;
  paused: boolean;
  onTime: (time: number, duration: number) => void;
  onEnded: () => void;
}

function VideoFrame({ videoId, title, sound, paused, onTime, onEnded }: VideoProps) {
  const ref = useRef<HTMLVideoElement>(null);
  const [src, setSrc] = useState<string>();
  const [muted, setMuted] = useState(!sound);

  useEffect(() => {
    let url: string | undefined;
    let alive = true;
    void getVideo(videoId).then((video) => {
      if (!alive) return;
      if (!video) { onEnded(); return; }
      url = URL.createObjectURL(video.blob);
      setSrc(url);
    });
    return () => { alive = false; if (url) URL.revokeObjectURL(url); };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [videoId]);

  useEffect(() => {
    const video = ref.current;
    if (!video || !src) return;
    if (paused) { video.pause(); return; }
    // Browsers refuse sound before the first touch; fall back to muted so the slide still plays.
    video.play().catch(() => { setMuted(true); video.muted = true; void video.play().catch(() => undefined); });
  }, [paused, src]);

  return (
    <section className={styles.videoFrame}>
      {src && (
        <video
          ref={ref}
          className={styles.video}
          src={src}
          muted={muted}
          playsInline
          onTimeUpdate={(e) => onTime(e.currentTarget.currentTime, e.currentTarget.duration || 0)}
          onEnded={onEnded}
        />
      )}
      <header className={styles.videoHeader}>
        <img src="/LOGO_HCC.jpg" alt="" className={styles.logoSmall} />
        <div className={styles.brand}>
          <span className={styles.eyebrowGold}>Video hướng dẫn</span>
          <h1 className={styles.videoTitle}>{title}</h1>
        </div>
        {muted && <span className={styles.mutedTag}>Đang tắt tiếng</span>}
      </header>
    </section>
  );
}

const FEATURE_ICONS = { chat: MessageSquareText, portal: BookOpen, dvc: Landmark, lookup: FileSearch, form: PenLine };
const POINT_ICONS = [Mic, PenLine, BookOpen];

function FeatureFrame({ slide, image }: { slide: FeatureSlide; image?: string }) {
  const Icon = FEATURE_ICONS[slide.icon] ?? MessageSquareText;
  const windowRef = useRef<HTMLDivElement>(null);
  const [scale, setScale] = useState(0.6);
  useLayoutEffect(() => {
    const el = windowRef.current;
    if (!el) return;
    const observer = new ResizeObserver(([entry]) => { if (entry) setScale(entry.contentRect.width / 1440); });
    observer.observe(el);
    return () => observer.disconnect();
  }, []);
  return (
    <section className={styles.featureFrame}>
      <div className={styles.featureText}>
        <span className={styles.featureEyebrow}>
          <span className={styles.featureIcon}><Icon size={28} aria-hidden="true" /></span>
          Tiện ích tại kiosk
        </span>
        <h1 className={styles.featureTitle}>{slide.title}</h1>
        <p className={styles.featureDesc}>{slide.description}</p>
        <ul className={styles.featurePoints}>
          {slide.points.filter(Boolean).map((point, i) => {
            const PointIcon = POINT_ICONS[i % POINT_ICONS.length] ?? BookOpen;
            return <li key={point}><PointIcon size={24} aria-hidden="true" />{point}</li>;
          })}
        </ul>
        <span className={styles.featureTab}>Có ở tab <strong>{slide.tabName}</strong> trên màn hình chính</span>
      </div>
      <div className={styles.featureVisual}>
        {slide.previewPath && image ? (
          <div className={styles.previewWindow}><img className={styles.previewImage} src={image} alt="" /></div>
        ) : slide.previewPath ? (
          <div ref={windowRef} className={styles.previewWindow} style={{ ['--preview-scale' as string]: scale }}>
            <iframe className={styles.previewFrame} src={slide.previewPath} title={`Xem trước ${slide.tabName}`} tabIndex={-1} aria-hidden="true" />
          </div>
        ) : (
          <div className={styles.featureBadge}><Icon size={160} strokeWidth={1.2} aria-hidden="true" /></div>
        )}
      </div>
    </section>
  );
}
