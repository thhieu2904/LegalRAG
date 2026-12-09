import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react';
import { BookOpen, ChevronLeft, ChevronRight, FileSearch, Landmark, MessageSquareText, PenLine, Pointer } from 'lucide-react';
import { videoUrl, type FeatureSlide, type IdleConfig } from '@/services/idleScreenService';
import { boardGrid, buildFrames, frameSeconds, groupName, type Frame } from './slides';
import { QrCode } from './QrCode';
import styles from './IdleScreen.module.css';

interface Props {
  config: IdleConfig;
  /** Admin preview: arrows to move between slides. Citizens never get manual navigation. */
  preview?: boolean;
  offline?: boolean;
}

const TICK = 250;

/**
 * Rotating idle (attract) screen. In the kiosk, the Windows app overlays this page and
 * closes it on the first touch, so the page itself never handles taps.
 */
export function IdleScreen({ config, preview = false, offline = false }: Props) {
  const frames = useMemo(() => buildFrames(config.slides), [config.slides]);
  const [index, setIndex] = useState(0);
  const [elapsed, setElapsed] = useState(0);
  const [videoLength, setVideoLength] = useState(0);
  const [cycle, setCycle] = useState(0);
  const frame = frames.length ? frames[index % frames.length] : undefined;
  const limit = frame ? frameSeconds(frame) : 0;
  const duration = Number.isFinite(limit) ? limit : videoLength;

  const go = useCallback((step: number) => {
    setElapsed(0);
    setVideoLength(0);
    setCycle((c) => c + 1);
    setIndex((i) => (frames.length ? (i + step + frames.length) % frames.length : 0));
  }, [frames.length]);

  // A new config can have fewer frames.
  useEffect(() => { setIndex((i) => (i < frames.length ? i : 0)); }, [frames.length]);

  // Slide clock. A video with no time limit takes its clock from the player instead.
  useEffect(() => {
    if (!frame || (frame.kind === 'video' && !Number.isFinite(limit))) return;
    const timer = window.setInterval(() => setElapsed((e) => e + TICK / 1000), TICK);
    return () => window.clearInterval(timer);
  }, [frame, limit, cycle]);

  useEffect(() => {
    if (Number.isFinite(limit) && limit > 0 && elapsed >= limit) go(1);
  }, [elapsed, limit, go]);

  const footerText = frame?.kind === 'qr' ? `${frame.items.length} thủ tục có hướng dẫn tại kiosk` : '';
  return (
    <div className={`${styles.root} ${preview ? styles.preview : ''}`} role="region" aria-label="Màn chờ">
      <div className={styles.progress} aria-hidden="true">
        <div className={styles.progressFill} style={{ width: duration > 0 ? `${Math.min(100, (elapsed / duration) * 100)}%` : '0%' }} />
      </div>
      {offline && <span className={styles.offline}>Đang dùng cấu hình đã lưu</span>}

      {!frame && <div className={styles.empty}>Chưa có slide nào được bật.</div>}
      {frame?.kind === 'qr' && <QrFrame key={frame.key} frame={frame} />}
      {frame?.kind === 'video' && (
        <VideoFrame
          key={`${frame.key}-${cycle}`}
          src={videoUrl(frame.slide.video_id)}
          title={frame.slide.title}
          sound={frame.slide.sound}
          onTime={(t, d) => { if (!Number.isFinite(limit)) setElapsed(t); setVideoLength(d); }}
          onEnded={() => go(1)}
        />
      )}
      {frame?.kind === 'feature' && <FeatureFrame key={`${frame.key}-${cycle}`} slide={frame.slide} />}

      <footer className={`${styles.footer} ${frame?.kind === 'video' ? styles.footerDark : ''}`}>
        <span className={styles.footerNote}>{footerText}</span>
        <div className={styles.dots} aria-label={`Slide ${index + 1} trên ${frames.length}`}>
          {preview && <button type="button" className={styles.navButton} aria-label="Slide trước" onClick={() => go(-1)}><ChevronLeft size={22} /></button>}
          {frames.map((f, i) => <span key={f.key} className={i === index ? styles.dotActive : styles.dot} />)}
          {preview && <button type="button" className={styles.navButton} aria-label="Slide sau" onClick={() => go(1)}><ChevronRight size={22} /></button>}
        </div>
        <span className={styles.footerNote}>Chạm màn hình để bắt đầu sử dụng</span>
      </footer>
    </div>
  );
}

function QrFrame({ frame }: { frame: Extract<Frame, { kind: 'qr' }> }) {
  const gridRef = useRef<HTMLDivElement>(null);
  const [box, setBox] = useState({ w: 0, h: 0 });
  const n = frame.items.length;
  // All procedures on one even grid (display only): 18 → 6×3, 20 → 5×4.
  const { cols, rows } = boardGrid(n);

  useLayoutEffect(() => {
    const el = gridRef.current;
    if (!el) return;
    const observer = new ResizeObserver(([entry]) => { if (entry) setBox({ w: entry.contentRect.width, h: entry.contentRect.height }); });
    observer.observe(el);
    return () => observer.disconnect();
  }, []);

  const gap = 16;
  const cellW = (box.w - gap * (cols - 1)) / cols;
  const cellH = (box.h - gap * (rows - 1)) / rows;
  // Tall cells (e.g. 6×3): code above the name. Wide cells (e.g. 5×4): code at the left.
  const stacked = cellH > cellW * 0.75;
  const qrMax = stacked ? Math.min(cellW * 0.62, cellH - 28 - 110) : Math.min(cellH - 28, cellW * 0.42);

  return (
    <section className={styles.qrFrame}>
      <header className={styles.qrHeader}>
        <img src="/LOGO_HCC.jpg" alt="" className={styles.logo} />
        <div className={styles.brand}>
          <span className={styles.eyebrow}>Trung tâm Phục vụ hành chính công · Xã Long Phú</span>
          <h1 className={styles.title}>{frame.title} <span className={styles.groupPill}>{frame.items.length} thủ tục</span></h1>
        </div>
        <div className={styles.scanTip}>
          <Pointer size={34} aria-hidden="true" />
          <span>Chạm màn hình để tra cứu và nộp hồ sơ ngay tại kiosk</span>
        </div>
      </header>
      <div
        ref={gridRef}
        className={styles.qrGridAll}
        style={{ gridTemplateColumns: `repeat(${cols}, minmax(0, 1fr))`, gridTemplateRows: `repeat(${rows}, minmax(0, 1fr))`, gap }}
      >
        {box.w > 0 && frame.items.map((p) => (
          <div key={p.id} className={stacked ? styles.qrCardStack : styles.qrCardRow}>
            <QrCode text={p.url} maxSize={qrMax} label={`Mã QR thủ tục ${p.name}`} />
            <div className={styles.qrName}>
              <span className={styles.qrGroup}>{groupName(p.group)}</span>
              <span className={styles.qrTitle}>{p.name}</span>
            </div>
          </div>
        ))}
      </div>
    </section>
  );
}

interface VideoProps {
  src: string;
  title: string;
  sound: boolean;
  onTime: (time: number, duration: number) => void;
  onEnded: () => void;
}

function VideoFrame({ src, title, sound, onTime, onEnded }: VideoProps) {
  const ref = useRef<HTMLVideoElement>(null);
  const [muted, setMuted] = useState(!sound);
  const [failed, setFailed] = useState(false);
  const ended = useRef(onEnded);
  ended.current = onEnded;

  useEffect(() => {
    const video = ref.current;
    if (!video) return;
    // The kiosk app allows sound without a touch. A normal browser does not: play muted then.
    video.play().catch(() => { setMuted(true); video.muted = true; void video.play().catch(() => undefined); });
  }, [src]);

  // A missing or broken video must not stop the rotation. Wait a little so a
  // config with one broken video does not spin.
  useEffect(() => {
    if (!failed) return;
    const timer = window.setTimeout(() => ended.current(), 5000);
    return () => window.clearTimeout(timer);
  }, [failed]);

  return (
    <section className={styles.videoFrame}>
      <header className={styles.videoHeader}>
        <img src="/LOGO_HCC.jpg" alt="" className={styles.logoSmall} />
        <div className={styles.brand}>
          <span className={styles.eyebrowGold}>Video hướng dẫn</span>
          <h1 className={styles.videoTitle}>{title}</h1>
        </div>
        {muted && !failed && <span className={styles.mutedTag}>Đang tắt tiếng</span>}
        {failed && <span className={styles.mutedTag}>Chưa phát được video này</span>}
      </header>
      <video
        ref={ref}
        className={styles.video}
        src={src}
        muted={muted}
        playsInline
        preload="auto"
        onTimeUpdate={(e) => onTime(e.currentTarget.currentTime, e.currentTarget.duration || 0)}
        onEnded={onEnded}
        onError={() => setFailed(true)}
      />
    </section>
  );
}

const FEATURE_ICONS = { chat: MessageSquareText, portal: BookOpen, dvc: Landmark, lookup: FileSearch, form: PenLine };

function FeatureFrame({ slide }: { slide: FeatureSlide }) {
  const Icon = FEATURE_ICONS[slide.icon] ?? MessageSquareText;
  return (
    <section className={styles.featureFrame}>
      <div className={styles.featureText}>
        <span className={styles.featureEyebrow}>
          <span className={styles.featureIcon}><Icon size={28} aria-hidden="true" /></span>
          Tiện ích tại kiosk
        </span>
        <h1 className={styles.featureTitle}>{slide.title}</h1>
        {slide.description && <p className={styles.featureDesc}>{slide.description}</p>}
        {slide.points.some(Boolean) && (
          <ul className={styles.featurePoints}>
            {slide.points.filter(Boolean).map((point, i) => <li key={`${i}-${point}`}><Icon size={22} aria-hidden="true" />{point}</li>)}
          </ul>
        )}
        <span className={styles.featureTab}>Có ở tab <strong>{slide.tab_name}</strong> trên màn hình chính</span>
      </div>
      <div className={styles.featureVisual}>
        <div className={styles.featureBadge}><Icon size={160} strokeWidth={1.2} aria-hidden="true" /></div>
      </div>
    </section>
  );
}
