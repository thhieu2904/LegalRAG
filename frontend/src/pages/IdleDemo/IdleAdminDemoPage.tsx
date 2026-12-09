import { useEffect, useState } from 'react';
import type { ChangeEvent } from 'react';
import { ArrowDown, ArrowUp, ChevronDown, ChevronUp } from 'lucide-react';
import { PROCEDURE_GROUPS, PROCEDURES } from './procedures';
import type { FeatureSlide, IdleConfig, QrSlide, Slide, StoredVideo, VideoSlide } from './idleConfig';
import {
  DEFAULT_CONFIG, deleteVideo, formatDuration, listVideos, loadConfig, newId, PORTAL_PATH, putVideo, readDuration, saveConfig,
} from './idleConfig';
import styles from './IdleAdminDemoPage.module.css';

const KIND_LABEL: Record<Slide['kind'], string> = { qr: 'Bảng thủ tục', video: 'Video', feature: 'Tính năng' };
const PREVIEWS = [
  { value: '/chat?desktop=1', label: 'Trang Chat AI (thu nhỏ)' },
  { value: PORTAL_PATH, label: 'Trang Văn bản thường gặp (thu nhỏ)' },
  { value: '', label: 'Chỉ biểu tượng' },
];

function slideSummary(slide: Slide, videos: StoredVideo[]): { detail: string; time: string } {
  if (slide.kind === 'qr') {
    const shown = PROCEDURES.length - slide.hiddenProcedures.length;
    return { detail: `${shown}/${PROCEDURES.length} thủ tục · ${slide.layout === 'groups' ? 'chia trang theo nhóm' : 'tất cả một trang'}`, time: `${slide.seconds} giây mỗi trang` };
  }
  if (slide.kind === 'video') {
    const video = videos.find((v) => v.id === slide.videoId);
    const length = video ? formatDuration(video.duration) : '';
    return {
      detail: video ? video.name : 'Chưa chọn video, slide sẽ được bỏ qua',
      time: slide.maxSeconds > 0 ? `Tối đa ${slide.maxSeconds} giây` : video ? `Hết video (${length})` : 'Hết video',
    };
  }
  return { detail: slide.description, time: `${slide.seconds} giây` };
}

interface AdminProps {
  /** Standalone HTML build: switch views in-page instead of opening routes. */
  onOpenPreview?: () => void;
  onOpenKiosk?: () => void;
}

export default function IdleAdminDemoPage({ onOpenPreview, onOpenKiosk }: AdminProps = {}) {
  const [config, setConfig] = useState<IdleConfig>(loadConfig);
  const [saved, setSaved] = useState<IdleConfig>(loadConfig);
  const [videos, setVideos] = useState<StoredVideo[]>([]);
  const [open, setOpen] = useState<string | null>(null);
  const [notice, setNotice] = useState<{ text: string; error?: boolean } | null>(null);
  const dirty = JSON.stringify(config) !== JSON.stringify(saved);

  const refreshVideos = () => void listVideos().then(setVideos).catch(() => setNotice({ text: 'Trình duyệt không cho lưu video.', error: true }));
  useEffect(refreshVideos, []);

  const patch = (next: Partial<IdleConfig>) => setConfig((c) => ({ ...c, ...next }));
  const patchSlide = (id: string, next: Partial<Slide>) =>
    setConfig((c) => ({ ...c, slides: c.slides.map((s) => (s.id === id ? ({ ...s, ...next } as Slide) : s)) }));
  const move = (index: number, step: number) => setConfig((c) => {
    const slides = [...c.slides];
    const [item] = slides.splice(index, 1);
    if (item) slides.splice(index + step, 0, item);
    return { ...c, slides };
  });
  const remove = (id: string) => setConfig((c) => ({ ...c, slides: c.slides.filter((s) => s.id !== id) }));
  const add = (kind: Slide['kind']) => {
    const id = newId('s');
    const slide: Slide = kind === 'qr'
      ? { id, kind, enabled: true, title: 'Bảng niêm yết thủ tục', layout: 'groups', seconds: 20, hiddenProcedures: [] }
      : kind === 'video'
        ? { id, kind, enabled: true, title: videos[0]?.name ?? 'Video hướng dẫn', videoId: videos[0]?.id ?? null, maxSeconds: 0, sound: false }
        : { id, kind, enabled: true, title: 'Tính năng mới', description: '', points: ['', '', ''], tabName: 'Chat AI', previewPath: '', icon: 'chat', seconds: 10 };
    setConfig((c) => ({ ...c, slides: [...c.slides, slide] }));
    setOpen(id);
  };

  const save = () => { saveConfig(config); setSaved(config); setNotice({ text: 'Đã lưu. Kiosk dùng cấu hình mới ở lần vào màn chờ kế tiếp.' }); };

  const upload = async (event: ChangeEvent<HTMLInputElement>) => {
    const files = [...(event.target.files ?? [])];
    event.target.value = '';
    for (const file of files) {
      if (!file.type.startsWith('video/')) { setNotice({ text: `${file.name} không phải video.`, error: true }); continue; }
      const duration = await readDuration(file);
      await putVideo({ id: newId('v'), name: file.name.replace(/\.[^.]+$/, ''), size: file.size, duration, blob: file });
    }
    refreshVideos();
  };

  const renameVideo = async (video: StoredVideo, name: string) => {
    if (!name.trim()) return;
    await putVideo({ ...video, name: name.trim() });
    refreshVideos();
  };

  const removeVideo = async (video: StoredVideo) => {
    const users = config.slides.filter((s) => s.kind === 'video' && s.videoId === video.id);
    if (users.length) {
      setNotice({ text: `Video đang dùng ở slide "${users[0]?.title}". Gỡ khỏi slide trước khi xóa.`, error: true });
      return;
    }
    await deleteVideo(video.id);
    refreshVideos();
  };

  const totalSeconds = config.slides.filter((s) => s.enabled).reduce((sum, s) => {
    if (s.kind === 'qr') {
      const pages = s.layout === 'groups' ? 3 : 1;
      return sum + s.seconds * pages;
    }
    if (s.kind === 'video') return sum + (s.maxSeconds || videos.find((v) => v.id === s.videoId)?.duration || 0);
    return sum + s.seconds;
  }, 0);

  return (
    <div className={styles.page}>
      <div className={styles.titleRow}>
        <div>
          <h1>Màn chờ kiosk</h1>
          <p className={styles.lead}>Hiện khi không ai chạm vào kiosk. Bản demo lưu trong trình duyệt này, chưa gửi lên máy chủ.</p>
        </div>
        <div className={styles.actions}>
          {onOpenPreview
            ? <button type="button" onClick={onOpenPreview}>Xem trước toàn màn hình</button>
            : <a className={styles.linkButton} href="/demo/man-cho" target="_blank" rel="noreferrer">Xem trước toàn màn hình</a>}
          {onOpenKiosk
            ? <button type="button" onClick={onOpenKiosk}>Mở kiosk demo</button>
            : <a className={styles.linkButton} href="/demo/kiosk" target="_blank" rel="noreferrer">Mở kiosk demo</a>}
          <button type="button" className={styles.primary} disabled={!dirty} onClick={save}>Lưu thay đổi</button>
        </div>
      </div>
      {notice && <p role={notice.error ? 'alert' : 'status'} className={notice.error ? styles.error : styles.success}>{notice.text}</p>}

      <section className={styles.section} aria-labelledby="idle-general">
        <div className={styles.sectionHeader}>
          <h2 id="idle-general">Cài đặt chung</h2>
          <label className={styles.switchLabel}>
            <input type="checkbox" checked={config.enabled} onChange={(e) => patch({ enabled: e.target.checked })} /> Bật màn chờ
          </label>
        </div>
        <div className={styles.fields}>
          <NumberField label="Vào màn chờ sau khi không chạm" unit="phút" value={config.idleSeconds / 60} min={0.5} step={0.5}
            onChange={(v) => patch({ idleSeconds: Math.round(v * 60) })} hint="Đề xuất 2 phút. Đặt 0,5 phút để thử nhanh." />
          <NumberField label='Hộp "Bạn còn đang sử dụng?" đếm' unit="giây" value={config.askSeconds} min={5} onChange={(v) => patch({ askSeconds: v })} />
          <NumberField label='Thanh "Chạm để bắt đầu" hiện trong' unit="giây" value={config.hintSeconds} min={3} onChange={(v) => patch({ hintSeconds: v })} />
        </div>
      </section>

      <section className={styles.section} aria-labelledby="idle-slides">
        <div className={styles.sectionHeader}>
          <div>
            <h2 id="idle-slides">Danh sách slide</h2>
            <p className={styles.muted}>Chạy theo thứ tự từ trên xuống, hết thì quay lại đầu. Một vòng khoảng {formatDuration(totalSeconds)}.</p>
          </div>
          <div className={styles.actions}>
            <button type="button" onClick={() => add('qr')}>+ Bảng thủ tục</button>
            <button type="button" onClick={() => add('video')}>+ Video</button>
            <button type="button" onClick={() => add('feature')}>+ Tính năng</button>
          </div>
        </div>
        <ol className={styles.slideList}>
          {config.slides.map((slide, i) => {
            const { detail, time } = slideSummary(slide, videos);
            const isOpen = open === slide.id;
            return (
              <li key={slide.id} className={slide.enabled ? styles.slide : styles.slideOff}>
                <div className={styles.slideRow}>
                  <div className={styles.order}>
                    <button type="button" aria-label="Lên trên" disabled={i === 0} onClick={() => move(i, -1)}><ArrowUp size={16} /></button>
                    <button type="button" aria-label="Xuống dưới" disabled={i === config.slides.length - 1} onClick={() => move(i, 1)}><ArrowDown size={16} /></button>
                  </div>
                  <span className={`${styles.kind} ${styles[slide.kind]}`}>{KIND_LABEL[slide.kind]}</span>
                  <div className={styles.slideText}>
                    <strong>{slide.title}</strong>
                    <span>{detail}</span>
                  </div>
                  <span className={styles.time}>{time}</span>
                  <label className={styles.switchLabel}>
                    <input type="checkbox" checked={slide.enabled} onChange={(e) => patchSlide(slide.id, { enabled: e.target.checked })} />
                    {slide.enabled ? 'Đang bật' : 'Đang tắt'}
                  </label>
                  <button type="button" onClick={() => setOpen(isOpen ? null : slide.id)} aria-expanded={isOpen}>
                    {isOpen ? <ChevronUp size={16} /> : <ChevronDown size={16} />} Sửa
                  </button>
                  <button type="button" className={styles.danger} onClick={() => remove(slide.id)}>Xóa</button>
                </div>
                {isOpen && slide.kind === 'qr' && <QrEditor slide={slide} onChange={(n) => patchSlide(slide.id, n)} />}
                {isOpen && slide.kind === 'video' && <VideoEditor slide={slide} videos={videos} onChange={(n) => patchSlide(slide.id, n)} />}
                {isOpen && slide.kind === 'feature' && <FeatureEditor slide={slide} onChange={(n) => patchSlide(slide.id, n)} />}
              </li>
            );
          })}
        </ol>
      </section>

      <section className={styles.section} aria-labelledby="idle-videos">
        <div className={styles.sectionHeader}>
          <div>
            <h2 id="idle-videos">Thư viện video</h2>
            <p className={styles.muted}>MP4 hoặc WebM. Video đang nằm trong slide phải gỡ khỏi slide trước khi xóa.</p>
          </div>
          <label className={styles.uploadButton}>
            Tải video lên
            <input type="file" accept="video/mp4,video/webm" multiple onChange={(e) => void upload(e)} />
          </label>
        </div>
        {videos.length ? (
          <div className={styles.videoGrid}>
            {videos.map((video) => <VideoCard key={video.id} video={video} config={config} onRename={renameVideo} onRemove={removeVideo} />)}
          </div>
        ) : <p className={styles.muted}>Chưa có video. Slide video sẽ được bỏ qua cho đến khi có video.</p>}
      </section>

      <p className={styles.muted}>
        <button type="button" onClick={() => setConfig(DEFAULT_CONFIG)}>Khôi phục mặc định</button>
      </p>
    </div>
  );
}

function NumberField({ label, unit, value, min, step = 1, onChange, hint }: { label: string; unit: string; value: number; min: number; step?: number; onChange: (v: number) => void; hint?: string }) {
  return (
    <label className={styles.field}>
      {label}
      <span className={styles.unitInput}>
        <input type="number" min={min} step={step} value={value} onChange={(e) => onChange(Math.max(min, Number(e.target.value) || min))} />
        <span>{unit}</span>
      </span>
      {hint && <small>{hint}</small>}
    </label>
  );
}

function QrEditor({ slide, onChange }: { slide: QrSlide; onChange: (n: Partial<QrSlide>) => void }) {
  const toggle = (id: string) => onChange({
    hiddenProcedures: slide.hiddenProcedures.includes(id) ? slide.hiddenProcedures.filter((x) => x !== id) : [...slide.hiddenProcedures, id],
  });
  return (
    <div className={styles.editor}>
      <div className={styles.fields}>
        <label className={styles.field}>Tên slide<input value={slide.title} onChange={(e) => onChange({ title: e.target.value })} /></label>
        <label className={styles.field}>Bố cục
          <select value={slide.layout} onChange={(e) => onChange({ layout: e.target.value as QrSlide['layout'] })}>
            <option value="groups">Chia trang theo nhóm, mã QR to (khuyên dùng)</option>
            <option value="all">Tất cả trên một trang, mã QR nhỏ</option>
          </select>
        </label>
        <NumberField label="Mỗi trang hiện" unit="giây" value={slide.seconds} min={5} onChange={(v) => onChange({ seconds: v })} />
      </div>
      <fieldset className={styles.procedures}>
        <legend>Thủ tục hiện trên bảng</legend>
        {PROCEDURE_GROUPS.map((group) => (
          <div key={group.id} className={styles.procGroup}>
            <strong>{group.name}</strong>
            {PROCEDURES.filter((p) => p.group === group.id).map((p) => (
              <label key={p.id}><input type="checkbox" checked={!slide.hiddenProcedures.includes(p.id)} onChange={() => toggle(p.id)} /> {p.name}</label>
            ))}
          </div>
        ))}
      </fieldset>
    </div>
  );
}

function VideoEditor({ slide, videos, onChange }: { slide: VideoSlide; videos: StoredVideo[]; onChange: (n: Partial<VideoSlide>) => void }) {
  return (
    <div className={styles.editor}>
      <div className={styles.fields}>
        <label className={styles.field}>Tiêu đề hiện trên video<input value={slide.title} onChange={(e) => onChange({ title: e.target.value })} /></label>
        <label className={styles.field}>Video
          <select value={slide.videoId ?? ''} onChange={(e) => onChange({ videoId: e.target.value || null })}>
            <option value="">Chưa chọn</option>
            {videos.map((v) => <option key={v.id} value={v.id}>{v.name} ({formatDuration(v.duration)})</option>)}
          </select>
        </label>
        <NumberField label="Chuyển slide sau (0 = khi hết video)" unit="giây" value={slide.maxSeconds} min={0} onChange={(v) => onChange({ maxSeconds: v })} />
      </div>
      <label className={styles.switchLabel}>
        <input type="checkbox" checked={slide.sound} onChange={(e) => onChange({ sound: e.target.checked })} /> Phát có tiếng
      </label>
    </div>
  );
}

function FeatureEditor({ slide, onChange }: { slide: FeatureSlide; onChange: (n: Partial<FeatureSlide>) => void }) {
  const setPoint = (i: number, value: string) => onChange({ points: slide.points.map((p, j) => (j === i ? value : p)) });
  return (
    <div className={styles.editor}>
      <div className={styles.fields}>
        <label className={styles.field}>Tiêu đề<input value={slide.title} onChange={(e) => onChange({ title: e.target.value })} /></label>
        <label className={styles.field}>Tên tab trên kiosk<input value={slide.tabName} onChange={(e) => onChange({ tabName: e.target.value })} /></label>
        <NumberField label="Thời lượng" unit="giây" value={slide.seconds} min={3} onChange={(v) => onChange({ seconds: v })} />
      </div>
      <label className={styles.field}>Mô tả một câu<textarea rows={2} value={slide.description} onChange={(e) => onChange({ description: e.target.value })} /></label>
      <div className={styles.fields}>
        {slide.points.map((point, i) => (
          <label key={i} className={styles.field}>Ý {i + 1}<input value={point} onChange={(e) => setPoint(i, e.target.value)} /></label>
        ))}
      </div>
      <div className={styles.fields}>
        <label className={styles.field}>Hình minh họa
          <select value={slide.previewPath} onChange={(e) => onChange({ previewPath: e.target.value })}>
            {PREVIEWS.map((p) => <option key={p.label} value={p.value}>{p.label}</option>)}
          </select>
        </label>
        <label className={styles.field}>Biểu tượng
          <select value={slide.icon} onChange={(e) => onChange({ icon: e.target.value as FeatureSlide['icon'] })}>
            <option value="chat">Chat</option>
            <option value="portal">Sách thủ tục</option>
            <option value="dvc">Cổng Dịch vụ công</option>
            <option value="lookup">Tra cứu</option>
            <option value="form">Biểu mẫu</option>
          </select>
        </label>
      </div>
    </div>
  );
}

function VideoCard({ video, config, onRename, onRemove }: {
  video: StoredVideo; config: IdleConfig; onRename: (v: StoredVideo, name: string) => Promise<void>; onRemove: (v: StoredVideo) => Promise<void>;
}) {
  const [url, setUrl] = useState<string>();
  const [name, setName] = useState(video.name);
  useEffect(() => {
    const u = URL.createObjectURL(video.blob);
    setUrl(u);
    return () => URL.revokeObjectURL(u);
  }, [video.blob]);
  const usedIn = config.slides.filter((s) => s.kind === 'video' && s.videoId === video.id).map((s) => s.title);
  return (
    <div className={styles.videoCard}>
      {url && <video src={url} controls preload="metadata" className={styles.videoThumb} />}
      <div className={styles.videoMeta}>
        <input aria-label="Tên video" value={name} onChange={(e) => setName(e.target.value)} onBlur={() => void onRename(video, name)} />
        <span className={styles.muted}>
          {formatDuration(video.duration)} · {(video.size / 1024 / 1024).toFixed(1)} MB · {usedIn.length ? `dùng ở "${usedIn.join('", "')}"` : 'chưa dùng'}
        </span>
        <button type="button" className={styles.danger} onClick={() => void onRemove(video)}>Xóa video</button>
      </div>
    </div>
  );
}
