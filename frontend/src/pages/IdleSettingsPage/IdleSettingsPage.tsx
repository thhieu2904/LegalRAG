import { useEffect, useState } from 'react';
import type { ReactNode } from 'react';
import {
  idleError, idleScreenService, MAX_VIDEO_BYTES, newSlideId, TAB_NAMES,
  type FeatureIcon, type IdleConfig, type IdleVideo, type Slide, type TabName,
} from '@/services/idleScreenService';
import { PROCEDURES, groupName, buildFrames } from '@/pages/IdleScreen/slides';
import styles from './IdleSettingsPage.module.css';

// Admin page "Màn chờ". Functional first; the layout will be polished later.

const KIND_LABEL: Record<Slide['kind'], string> = { qr: 'Bảng QR thủ tục', video: 'Video', feature: 'Giới thiệu tính năng' };
const ICONS: { id: FeatureIcon; label: string }[] = [
  { id: 'chat', label: 'Chat' }, { id: 'portal', label: 'Sổ tay' }, { id: 'dvc', label: 'Trụ sở' },
  { id: 'lookup', label: 'Tra cứu' }, { id: 'form', label: 'Biểu mẫu' },
];

function mb(bytes: number) {
  return `${(bytes / (1024 * 1024)).toLocaleString('vi-VN', { maximumFractionDigits: 1 })} MB`;
}

function blankSlide(kind: Slide['kind']): Slide {
  const id = newSlideId(kind);
  if (kind === 'qr') return { id, kind, enabled: true, title: 'Bảng niêm yết thủ tục', seconds: 20, hidden_procedures: [] };
  if (kind === 'video') return { id, kind, enabled: true, title: 'Video hướng dẫn', video_id: null, max_seconds: 0, sound: false };
  return { id, kind, enabled: true, title: 'Tính năng mới', description: '', points: [], tab_name: 'Chat AI', icon: 'chat', seconds: 12 };
}

function NumberField({ label, value, min, max, onChange, hint }: {
  label: string; value: number; min: number; max: number; onChange: (value: number) => void; hint?: string;
}) {
  return <label className={styles.field}>
    <span>{label}</span>
    <input type="number" inputMode="numeric" min={min} max={max} value={Number.isFinite(value) ? value : ''}
      onChange={(e) => onChange(e.target.valueAsNumber)} />
    {hint && <small>{hint}</small>}
  </label>;
}

export default function IdleSettingsPage() {
  const [version, setVersion] = useState(0);
  const [config, setConfig] = useState<IdleConfig | null>(null);
  const [videos, setVideos] = useState<IdleVideo[]>([]);
  const [dirty, setDirty] = useState(false);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<{ text: string; error?: boolean } | null>(null);
  const [upload, setUpload] = useState<{ file: File | null; name: string; progress: number | null }>({ file: null, name: '', progress: null });

  const load = async (signal?: AbortSignal) => {
    try {
      const [state, items] = await Promise.all([idleScreenService.config(signal), idleScreenService.videos(signal)]);
      setVersion(state.version);
      setConfig(state.config);
      setVideos(items);
      setDirty(false);
    } catch (error) {
      if (!signal?.aborted) setMessage({ text: idleError(error, 'Không tải được cấu hình màn chờ.'), error: true });
    }
  };

  useEffect(() => {
    const controller = new AbortController();
    void load(controller.signal);
    return () => controller.abort();
  }, []);

  useEffect(() => {
    if (!dirty) return;
    const warn = (event: BeforeUnloadEvent) => event.preventDefault();
    window.addEventListener('beforeunload', warn);
    return () => window.removeEventListener('beforeunload', warn);
  }, [dirty]);

  if (!config) {
    return <div className={styles.page}><h1>Màn chờ</h1>{message ? <p className={styles.error}>{message.text}</p> : <p>Đang tải…</p>}</div>;
  }

  const change = (next: Partial<IdleConfig>) => { setConfig({ ...config, ...next }); setDirty(true); setMessage(null); };
  const changeSlide = (index: number, next: Partial<Slide>) =>
    change({ slides: config.slides.map((s, i) => (i === index ? { ...s, ...next } as Slide : s)) });
  const move = (index: number, step: number) => {
    const slides = [...config.slides];
    const target = index + step;
    if (target < 0 || target >= slides.length) return;
    [slides[index], slides[target]] = [slides[target]!, slides[index]!];
    change({ slides });
  };

  const save = async () => {
    setBusy(true);
    try {
      const state = await idleScreenService.save(version, config);
      setVersion(state.version);
      setConfig(state.config);
      setDirty(false);
      setMessage({ text: 'Đã lưu. Kiosk dùng cấu hình mới ở lần chờ tiếp theo (tối đa 1 phút để app nhận thời gian chờ mới).' });
    } catch (error) {
      setMessage({ text: idleError(error, 'Chưa lưu được. Thử lại.'), error: true });
    } finally {
      setBusy(false);
    }
  };

  const sendVideo = async () => {
    if (!upload.file) return;
    if (upload.file.size > MAX_VIDEO_BYTES) { setMessage({ text: 'Video lớn hơn 100 MB.', error: true }); return; }
    setUpload({ ...upload, progress: 0 });
    try {
      const video = await idleScreenService.upload(upload.file, upload.name, (progress) => setUpload((u) => ({ ...u, progress })));
      setVideos([video, ...videos]);
      setUpload({ file: null, name: '', progress: null });
      setMessage({ text: `Đã tải lên "${video.name}". Thêm slide Video để đưa vào màn chờ.` });
    } catch (error) {
      setUpload((u) => ({ ...u, progress: null }));
      setMessage({ text: idleError(error, 'Chưa tải lên được video.'), error: true });
    }
  };

  const removeVideo = async (video: IdleVideo) => {
    if (!window.confirm(`Xóa video "${video.name}"?`)) return;
    try {
      await idleScreenService.remove(video.id);
      setVideos(videos.filter((v) => v.id !== video.id));
    } catch (error) {
      setMessage({ text: idleError(error, 'Chưa xóa được video.'), error: true });
    }
  };

  const frameCount = buildFrames(config.slides).length;
  return <div className={styles.page}>
    <div className={styles.header}>
      <h1>Màn chờ</h1>
      <div className={styles.actions}>
        <a className={styles.secondary} href="/man-cho?preview=1" target="_blank" rel="noreferrer">Xem trước (bản đã lưu)</a>
        <button type="button" className={styles.primary} disabled={busy || !dirty} onClick={() => void save()}>
          {busy ? 'Đang lưu…' : dirty ? 'Lưu thay đổi' : 'Đã lưu'}
        </button>
      </div>
    </div>
    {message && <p className={message.error ? styles.error : styles.notice} role="status">{message.text}</p>}

    <section className={styles.section}>
      <h2>Thời gian chờ</h2>
      <label className={styles.check}>
        <input type="checkbox" checked={config.enabled} onChange={(e) => change({ enabled: e.target.checked })} />
        Bật màn chờ trên kiosk
      </label>
      <div className={styles.row}>
        <NumberField label="Không ai dùng trong (phút)" value={config.idle_minutes} min={1} max={120}
          onChange={(idle_minutes) => change({ idle_minutes })} hint="Từ 1 đến 120 phút" />
        <NumberField label='Hỏi "Bạn còn đang sử dụng?" trong (giây)' value={config.ask_seconds} min={10} max={120}
          onChange={(ask_seconds) => change({ ask_seconds })} hint="Hết giờ: xóa phiên của người trước rồi hiện màn chờ" />
      </div>
    </section>

    <section className={styles.section}>
      <div className={styles.header}>
        <h2>Slide ({frameCount} trang đang bật)</h2>
        <div className={styles.actions}>
          {(['qr', 'video', 'feature'] as const).map((kind) =>
            <button key={kind} type="button" onClick={() => change({ slides: [...config.slides, blankSlide(kind)] })}>+ {KIND_LABEL[kind]}</button>)}
        </div>
      </div>
      {config.slides.length === 0 && <p>Chưa có slide nào.</p>}
      <ol className={styles.slides}>
        {config.slides.map((slide, index) => <li key={slide.id} className={styles.slide}>
          <div className={styles.slideHead}>
            <label className={styles.check}>
              <input type="checkbox" checked={slide.enabled} onChange={(e) => changeSlide(index, { enabled: e.target.checked })} />
              <strong>{index + 1}. {KIND_LABEL[slide.kind]}</strong>
            </label>
            <div className={styles.actions}>
              <button type="button" aria-label="Lên" disabled={index === 0} onClick={() => move(index, -1)}>↑</button>
              <button type="button" aria-label="Xuống" disabled={index === config.slides.length - 1} onClick={() => move(index, 1)}>↓</button>
              <button type="button" className={styles.danger} onClick={() => change({ slides: config.slides.filter((_, i) => i !== index) })}>Bỏ slide</button>
            </div>
          </div>
          <div className={styles.row}>
            <label className={styles.field}><span>Tiêu đề</span>
              <input value={slide.title} maxLength={120} onChange={(e) => changeSlide(index, { title: e.target.value })} /></label>
            {slide.kind !== 'video' && <NumberField label={slide.kind === 'qr' ? 'Mỗi trang QR hiện (giây)' : 'Hiện trong (giây)'}
              value={slide.seconds} min={5} max={600} onChange={(seconds) => changeSlide(index, { seconds })} />}
          </div>
          {slide.kind === 'qr' && <SlideQr hidden={slide.hidden_procedures}
            onChange={(hidden_procedures) => changeSlide(index, { hidden_procedures })} />}
          {slide.kind === 'video' && <div className={styles.row}>
            <label className={styles.field}><span>Video</span>
              <select value={slide.video_id ?? ''} onChange={(e) => changeSlide(index, { video_id: e.target.value || null })}>
                <option value="">— Chọn video đã tải lên —</option>
                {videos.map((v) => <option key={v.id} value={v.id}>{v.name}</option>)}
              </select></label>
            <NumberField label="Chuyển slide sau (giây)" value={slide.max_seconds} min={0} max={3600}
              onChange={(max_seconds) => changeSlide(index, { max_seconds })} hint="0 = chuyển khi video phát hết" />
            <label className={styles.check}>
              <input type="checkbox" checked={slide.sound} onChange={(e) => changeSlide(index, { sound: e.target.checked })} />
              Phát tiếng
            </label>
          </div>}
          {slide.kind === 'feature' && <>
            <label className={styles.field}><span>Mô tả</span>
              <textarea rows={2} maxLength={400} value={slide.description} onChange={(e) => changeSlide(index, { description: e.target.value })} /></label>
            <label className={styles.field}><span>Điểm nổi bật (mỗi dòng một ý, tối đa 5)</span>
              <textarea rows={3} value={slide.points.join('\n')}
                onChange={(e) => changeSlide(index, { points: e.target.value.split('\n').slice(0, 5).map((p) => p.slice(0, 120)) })} /></label>
            <div className={styles.row}>
              <label className={styles.field}><span>Có ở tab</span>
                <select value={slide.tab_name} onChange={(e) => changeSlide(index, { tab_name: e.target.value as TabName })}>
                  {TAB_NAMES.map((name) => <option key={name}>{name}</option>)}
                </select></label>
              <label className={styles.field}><span>Biểu tượng</span>
                <select value={slide.icon} onChange={(e) => changeSlide(index, { icon: e.target.value as FeatureIcon })}>
                  {ICONS.map((icon) => <option key={icon.id} value={icon.id}>{icon.label}</option>)}
                </select></label>
            </div>
          </>}
        </li>)}
      </ol>
    </section>

    <section className={styles.section}>
      <h2>Video</h2>
      <p className={styles.hint}>MP4 hoặc WebM, tối đa 100 MB. Video lưu trong kho MinIO của hệ thống.</p>
      <div className={styles.row}>
        <label className={styles.field}><span>Tệp video</span>
          <input type="file" accept="video/mp4,video/webm" onChange={(e) => setUpload({ ...upload, file: e.target.files?.[0] ?? null })} /></label>
        <label className={styles.field}><span>Tên hiển thị</span>
          <input value={upload.name} maxLength={120} placeholder="Lấy theo tên tệp nếu để trống"
            onChange={(e) => setUpload({ ...upload, name: e.target.value })} /></label>
        <button type="button" className={styles.primary} disabled={!upload.file || upload.progress !== null} onClick={() => void sendVideo()}>
          {upload.progress === null ? 'Tải lên' : `Đang tải ${Math.round(upload.progress * 100)}%`}
        </button>
      </div>
      <Table empty="Chưa có video." rows={videos.map((v) => [
        v.name, mb(v.size), v.content_type === 'video/webm' ? 'WebM' : 'MP4',
        <button key="x" type="button" className={styles.danger} onClick={() => void removeVideo(v)}>Xóa</button>,
      ])} head={['Tên', 'Dung lượng', 'Định dạng', '']} />
    </section>
  </div>;
}

function SlideQr({ hidden, onChange }: { hidden: string[]; onChange: (hidden: string[]) => void }) {
  return <details className={styles.details}>
    <summary>Thủ tục hiển thị: {PROCEDURES.length - hidden.filter((id) => PROCEDURES.some((p) => p.id === id)).length}/{PROCEDURES.length}
      {' '}(chia trang theo nhóm, tối đa 8 mã mỗi trang để quét được)</summary>
    <div className={styles.procedures}>
      {PROCEDURES.map((p) => <label key={p.id} className={styles.check}>
        <input type="checkbox" checked={!hidden.includes(p.id)}
          onChange={(e) => onChange(e.target.checked ? hidden.filter((id) => id !== p.id) : [...hidden, p.id])} />
        {p.name} <small>({groupName(p.group)})</small>
      </label>)}
    </div>
  </details>;
}

function Table({ head, rows, empty }: { head: string[]; rows: ReactNode[][]; empty: string }) {
  if (!rows.length) return <p>{empty}</p>;
  return <div className={styles.tableWrap}><table className={styles.table}>
    <thead><tr>{head.map((h) => <th key={h}>{h}</th>)}</tr></thead>
    <tbody>{rows.map((row, i) => <tr key={i}>{row.map((cell, j) => <td key={j}>{cell}</td>)}</tr>)}</tbody>
  </table></div>;
}
