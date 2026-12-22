import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { BookOpen, Check, ChevronLeft, ChevronRight, FileSearch, Landmark, MessageSquareText, PenLine } from 'lucide-react';
import { videoUrl, type FeatureSlide, type IdleConfig } from '@/services/idleScreenService';
import { buildFrames, clockText, type Frame } from './slides';
import { KioskBrand, ProcedureBoard } from './ProcedureBoard';
import styles from './IdleScreen.module.css';

interface Props {
  config: IdleConfig;
  preview?: boolean;
  status?: string;
}

export function IdleScreen({ config, preview = false, status }: Props) {
  const frames = useMemo(() => buildFrames(config), [config]);
  const [cursor, setCursor] = useState({ key: '', cycle: 0 });
  const [broken, setBroken] = useState<string[]>([]);
  const available = frames.filter((frame) => frame.kind !== 'video' || !broken.includes(frame.slide.video_id));
  const index = Math.max(0, available.findIndex((frame) => frame.key === cursor.key));
  const frame = available[index];
  const go = (step: number) => {
    const next = available[(index + step + available.length) % available.length];
    if (next) setCursor({ key: next.key, cycle: cursor.cycle + 1 });
  };
  const nextTitle = available.length > 1 ? available[(index + 1) % available.length]?.title : undefined;
  const footer = <>
    <span>{preview ? 'Bản xem trước' : 'Chạm màn hình để bắt đầu sử dụng'}{status && <small>{status}</small>}</span>
    <div className={styles.dots} aria-label={frame ? `Slide ${index + 1} trên ${available.length}` : undefined}>
      {preview && available.length > 1 && <button type="button" aria-label="Slide trước" onClick={() => go(-1)}><ChevronLeft /></button>}
      {available.length > 1 && available.map((item) => <span key={item.key} className={item.key === frame?.key ? styles.current : ''} />)}
      {preview && available.length > 1 && <button type="button" aria-label="Slide sau" onClick={() => go(1)}><ChevronRight /></button>}
    </div>
  </>;

  return <div className={styles.root} role="region" aria-label="Màn chờ">
    <KioskBrand />
    {!frame ? <>
      <p className={styles.empty}>{broken.length ? 'Không phát được video.' : 'Chưa có slide nào được bật.'}</p>
      <footer className={styles.footer}>{footer}</footer>
    </> : <ActiveSlide key={`${frame.key}-${frame.kind === 'video' ? frame.slide.video_id : ''}-${cursor.cycle}`}
      frame={frame} nextTitle={nextTitle} footer={footer} advance={() => go(1)} fail={(id) => {
        const next = available.slice(index + 1).concat(available.slice(0, index))
          .find((item) => item.kind !== 'video' || item.slide.video_id !== id);
        setBroken((ids) => [...ids, id]);
        setCursor({ key: next?.key ?? '', cycle: cursor.cycle + 1 });
      }} />}
  </div>;
}

function ActiveSlide({ frame, nextTitle, footer, advance, fail }: {
  frame: Frame;
  nextTitle?: string;
  footer: React.ReactNode;
  advance: () => void;
  fail: (id: string) => void;
}) {
  const [elapsed, setElapsed] = useState(0);
  const [videoDuration, setVideoDuration] = useState(Infinity);
  const limit = frame.kind === 'video' ? frame.slide.max_seconds || Infinity
    : frame.kind === 'qr' ? frame.seconds : frame.slide.seconds;
  const duration = frame.kind === 'video' ? Math.min(videoDuration, limit) : limit;
  const hasNext = nextTitle !== undefined;
  const advanceRef = useRef(advance);
  useEffect(() => { advanceRef.current = advance; }, [advance]);

  useEffect(() => {
    if (frame.kind === 'video' || !hasNext) return;
    const start = performance.now();
    const timer = window.setInterval(() => {
      const time = (performance.now() - start) / 1000;
      if (time >= limit) advanceRef.current();
      else setElapsed(time);
    }, 250);
    return () => window.clearInterval(timer);
  }, [frame.kind, hasNext, limit]);

  const onVideoTime = useCallback((time: number, length: number) => {
    setElapsed(time);
    setVideoDuration(length);
    if (hasNext && time >= limit) advanceRef.current();
  }, [hasNext, limit]);

  return <>
    {frame.kind === 'qr' && <ProcedureBoard items={frame.items} />}
    {frame.kind === 'feature' && <FeatureFrame slide={frame.slide} />}
    {frame.kind === 'video' && <VideoFrame slide={frame.slide} loop={!hasNext} time={onVideoTime}
      advance={advance} fail={fail} />}
    <footer className={styles.footer}>
      {footer}
      {nextTitle !== undefined && <div className={styles.clock}>
        <span>{clockText(nextTitle, duration, elapsed)}</span>
        <span className={styles.track} aria-hidden="true"><span style={{
          width: Number.isFinite(duration) && duration > 0 ? `${Math.min(100, elapsed / duration * 100)}%` : '0%',
        }} /></span>
      </div>}
    </footer>
  </>;
}

function VideoFrame({ slide, loop, time, advance, fail }: {
  slide: FeatureVideo;
  loop: boolean;
  time: (elapsed: number, duration: number) => void;
  advance: () => void;
  fail: (id: string) => void;
}) {
  const ref = useRef<HTMLVideoElement>(null);
  const [muted, setMuted] = useState(!slide.sound);
  const [playing, setPlaying] = useState(false);
  const callbacks = useRef({ time, fail });
  useEffect(() => { callbacks.current = { time, fail }; }, [time, fail]);

  useEffect(() => {
    const video = ref.current;
    if (!video) return;
    let live = true;
    let lastProgress = performance.now();
    let previous = video.currentTime;
    const skip = () => { if (live) callbacks.current.fail(slide.video_id); };
    video.addEventListener('error', skip);
    void video.play().catch(() => {
      if (!live) return;
      video.muted = true;
      setMuted(true);
      void video.play().catch(skip);
    });
    const timer = window.setInterval(() => {
      const current = video.currentTime;
      if (current !== previous) {
        previous = current;
        lastProgress = performance.now();
      } else if (performance.now() - lastProgress >= 8000) {
        skip();
        return;
      }
      callbacks.current.time(current, video.duration || Infinity);
    }, 250);
    return () => { live = false; window.clearInterval(timer); video.removeEventListener('error', skip); };
  }, [slide.video_id]);

  return <section className={styles.frame}>
    <div className={styles.boardTop}>
      <h1>{slide.title}</h1>
      {muted && <span>Đang tắt tiếng</span>}
    </div>
    <div className={styles.videoStage}>
      {!playing && <span>Đang tải video…</span>}
      <video ref={ref} src={videoUrl(slide.video_id)} muted={muted} loop={loop} playsInline preload="auto"
        onPlaying={() => setPlaying(true)} onEnded={advance} />
    </div>
  </section>;
}

type FeatureVideo = Extract<Frame, { kind: 'video' }>['slide'];
const ICONS = { chat: MessageSquareText, portal: BookOpen, dvc: Landmark, lookup: FileSearch, form: PenLine };

function FeatureFrame({ slide }: { slide: FeatureSlide }) {
  const [failedImage, setFailedImage] = useState<FeatureSlide['image']>('');
  const Icon = ICONS[slide.icon] ?? MessageSquareText;
  return <section className={styles.featureFrame}>
    <div>
      <span className={styles.featureLabel}>Tiện ích tại kiosk</span>
      <h1>{slide.title}</h1>
      {slide.description && <p>{slide.description}</p>}
      {slide.points.some(Boolean) && <ul>
        {slide.points.filter(Boolean).map((point, index) => <li key={index}><Check size="1.35em" aria-hidden="true" />{point}</li>)}
      </ul>}
      <span className={styles.featureTab}>Có ở tab <strong>{slide.tab_name}</strong> trên màn hình chính</span>
    </div>
    <div className={styles.featureVisual}>
      {slide.image && slide.image !== failedImage ? <img onError={() => setFailedImage(slide.image)} src={`/idle/${slide.image}.jpg`} alt={`Giao diện ${slide.tab_name}`} />
        : <Icon size={150} strokeWidth={1.2} aria-hidden="true" />}
    </div>
  </section>;
}
