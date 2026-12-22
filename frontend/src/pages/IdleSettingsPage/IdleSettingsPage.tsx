import { useEffect, useRef, useState } from 'react';
import {
  idleError, idleScreenService, MAX_VIDEO_BYTES, newIdleId, TAB_NAMES,
  type FeatureIcon, type FeatureImage, type IdleConfig, type IdleVideo, type Procedure, type ProcedureGroup, type Slide, type TabName,
} from '@/services/idleScreenService';
import { PROCEDURES, PROCEDURE_GROUPS, procedureUrl, selectedProcedures, buildFrames } from '@/pages/IdleScreen/slides';
import { QrCode } from '@/pages/IdleScreen/QrCode';
import { IdleScreen } from '@/pages/IdleScreen/IdleScreen';
import styles from './IdleSettingsPage.module.css';

const KIND_LABEL: Record<Slide['kind'], string> = { qr: 'Bảng QR thủ tục', video: 'Video', feature: 'Giới thiệu tính năng' };
const ICONS: { id: FeatureIcon; label: string }[] = [
  { id: 'chat', label: 'Chat' }, { id: 'portal', label: 'Sổ tay' }, { id: 'dvc', label: 'Trụ sở' },
  { id: 'lookup', label: 'Tra cứu' }, { id: 'form', label: 'Biểu mẫu' },
];

function mb(bytes: number) {
  return `${(bytes / (1024 * 1024)).toLocaleString('vi-VN', { maximumFractionDigits: 1 })} MB`;
}

function blankSlide(kind: Slide['kind']): Slide {
  const id = newIdleId(kind);
  if (kind === 'qr') return { id, kind, enabled: true, title: 'Bảng QR', seconds: 30 };
  if (kind === 'video') return { id, kind, enabled: true, title: 'Video hướng dẫn', video_id: null, max_seconds: 0, sound: false };
  return { id, kind, enabled: true, title: 'Tính năng mới', description: '', points: [], tab_name: 'Chat AI', icon: 'chat', image: '', seconds: 12 };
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
  const previewDialog = useRef<HTMLDialogElement>(null);
  const [preview, setPreview] = useState(false);
  const [version, setVersion] = useState(0);
  const latestConfig = useRef<IdleConfig | null>(null);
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
      latestConfig.current = state.config;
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

  useEffect(() => { if (preview) previewDialog.current?.showModal(); }, [preview]);

  if (!config) {
    return <div className={styles.page}><h1>Màn chờ</h1>{message ? <p className={styles.error}>{message.text}</p> : <p>Đang tải…</p>}</div>;
  }

  const change = (next: Partial<IdleConfig>) => {
    const draft = { ...config, ...next };
    latestConfig.current = draft;
    setConfig(draft);
    setDirty(true);
    setMessage(null);
  };
  const changeSlide = (index: number, next: Partial<Slide>) =>
    change({ slides: config.slides.map((s, i) => (i === index ? { ...s, ...next } as Slide : s)) });
  const move = (index: number, step: number) => {
    const slides = [...config.slides];
    const target = index + step;
    if (target < 0 || target >= slides.length) return;
    [slides[index], slides[target]] = [slides[target]!, slides[index]!];
    change({ slides });
  };

  const procedures = config.procedures ?? PROCEDURES;
  const invalidProcedures = procedures.some((item) => !item.name.trim() || !procedureUrl(item.url));
  const save = async () => {
    if (invalidProcedures) return;
    setBusy(true);
    try {
      const state = await idleScreenService.save(version, config);
      setVersion(state.version);
      if (latestConfig.current === config) {
        latestConfig.current = state.config;
        setConfig(state.config);
        setDirty(false);
      }
      setMessage({ text: 'Đã lưu. Các trang đang mở nhận cấu hình mới trong khoảng 5 phút.' });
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
      setVideos((current) => [video, ...current]);
      setUpload({ file: null, name: '', progress: null });
      setMessage({ text: `Đã tải lên "${video.name}". Video đã có trong tab Video hướng dẫn.` });
    } catch (error) {
      setUpload((u) => ({ ...u, progress: null }));
      setMessage({ text: idleError(error, 'Chưa tải lên được video.'), error: true });
    }
  };

  const removeVideo = async (video: IdleVideo) => {
    if (!window.confirm(`Xóa video "${video.name}"?`)) return;
    try {
      await idleScreenService.remove(video.id);
      setVideos((current) => current.filter((v) => v.id !== video.id));
    } catch (error) {
      setMessage({ text: idleError(error, 'Chưa xóa được video.'), error: true });
    }
  };

  const renameVideo = async (id: string, name: string) => {
    try {
      const item = await idleScreenService.rename(id, name);
      setVideos((current) => current.map((video) => video.id === id ? item : video));
      setMessage({ text: 'Đã đổi tên video.' });
    } catch (error) {
      setMessage({ text: idleError(error, 'Chưa đổi được tên video.'), error: true });
    }
  };

  const frameCount = buildFrames(config).length;
  return <div className={styles.page}>
    <div className={styles.header}>
      <h1>Màn chờ</h1>
      <div className={styles.actions}>
        <button type="button" disabled={invalidProcedures} onClick={() => setPreview(true)}>Xem trước</button>
        <button type="button" className={styles.primary} disabled={busy || !dirty || invalidProcedures} onClick={() => void save()}>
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
      <ProcedureSettings items={procedures} count={selectedProcedures(config).length}
        onChange={(items) => change({ procedures: items })} />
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
            {slide.kind !== 'video' && <NumberField label={slide.kind === 'qr' ? 'Bảng QR hiện trong (giây)' : 'Hiện trong (giây)'}
              value={slide.seconds} min={5} max={600} onChange={(seconds) => changeSlide(index, { seconds })} />}
          </div>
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
              <label className={styles.field}><span>Ảnh minh họa</span>
                <select value={slide.image ?? ''} onChange={(e) => changeSlide(index, { image: e.target.value as FeatureImage })}>
                  <option value="">Dùng biểu tượng</option><option value="chat">Chat AI</option>
                  <option value="portal">Thủ tục thường gặp</option><option value="portal-full">Cổng Dịch vụ công</option>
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
      <p className={styles.hint}>MP4 hoặc WebM, tối đa 100 MB. Mọi video trong kho đều hiện ở tab Video hướng dẫn. Chọn video trong một slide để phát trên màn chờ.</p>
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
      {videos.length ? <div className={styles.tableWrap}><table className={styles.table}>
        <thead><tr><th>Tên</th><th>Dung lượng</th><th>Định dạng</th><th>Thao tác</th></tr></thead>
        <tbody>{videos.map((item) => <VideoRow key={item.id} video={item} rename={renameVideo} remove={removeVideo} />)}</tbody>
      </table></div> : <p>Chưa có video.</p>}
    </section>
    <dialog ref={previewDialog} className={styles.preview} onClose={() => setPreview(false)} aria-label="Xem trước màn chờ">
      {preview && <><IdleScreen config={config} preview />
        <button className={styles.closePreview} type="button" autoFocus onClick={() => previewDialog.current?.close()}>Đóng xem trước</button></>}
    </dialog>
  </div>;
}

function VideoRow({ video, rename, remove }: {
  video: IdleVideo;
  rename: (id: string, name: string) => Promise<void>;
  remove: (video: IdleVideo) => Promise<void>;
}) {
  const [name, setName] = useState(video.name);
  const [busy, setBusy] = useState(false);
  return <tr>
    <td><input value={name} maxLength={120} aria-label="Tên video" onChange={(e) => setName(e.target.value)} /></td>
    <td>{mb(video.size)}</td>
    <td>{video.content_type === 'video/webm' ? 'WebM' : 'MP4'}</td>
    <td><div className={styles.actions}>
      <button type="button" disabled={busy || !name.trim() || name.trim() === video.name} onClick={async () => {
        setBusy(true);
        try { await rename(video.id, name.trim()); } finally { setBusy(false); }
      }}>Lưu tên</button>
      <button type="button" disabled={busy} className={styles.danger} onClick={() => void remove(video)}>Xóa</button>
    </div></td>
  </tr>;
}

function ProcedureSettings({ items, count, onChange }: { items: Procedure[]; count: number; onChange: (items: Procedure[]) => void }) {
  const change = (id: string, values: Partial<Procedure>) => onChange(items.map((item) => item.id === id ? { ...item, ...values } : item));
  return <>
    <div className={styles.header}>
      <h2>Thủ tục niêm yết</h2>
      <div className={styles.actions}>
        <span>Đã chọn {count}/{items.length}</span>
        <button type="button" disabled={items.length >= 200} onClick={() => onChange([...items, {
          id: newIdleId('procedure'), name: '', group: 'civil', url: '', selected: true, custom: true,
        }])}>Thêm thủ tục</button>
      </div>
    </div>
    <p className={styles.hint}>Danh sách này dùng cho cả màn chờ và tab Thủ tục niêm yết.</p>
    <div className={styles.tableWrap}><table className={styles.table}>
      <thead><tr><th>Chọn</th><th>Mã QR</th><th>Tên</th><th>Nhóm</th><th>Liên kết</th><th>Thao tác</th></tr></thead>
      <tbody>{items.map((item) => {
        const url = procedureUrl(item.url);
        const host = url?.hostname.replace(/\.$/, '');
        const official = host === 'dichvucong.gov.vn' || host?.endsWith('.dichvucong.gov.vn');
        return <tr key={item.id}>
          <td><input type="checkbox" checked={item.selected} aria-label={item.name || 'Chọn thủ tục'}
            onChange={(e) => change(item.id, { selected: e.target.checked })} /></td>
          <td>{url && <QrCode text={item.url.trim()} maxSize={62} label={'Mã QR ' + item.name} />}</td>
          <td><input value={item.name} maxLength={160} aria-label="Tên thủ tục" aria-invalid={!item.name.trim()}
            onChange={(e) => change(item.id, { name: e.target.value })} />
            {!item.name.trim() && <small className={styles.invalid}>Nhập tên thủ tục.</small>}</td>
          <td><select value={item.group} aria-label="Nhóm thủ tục" onChange={(e) => change(item.id, { group: e.target.value as ProcedureGroup })}>
            {PROCEDURE_GROUPS.map((group) => <option key={group.id} value={group.id}>{group.name}</option>)}
          </select></td>
          <td><input type="url" value={item.url} maxLength={2000} aria-label="Liên kết thủ tục" aria-invalid={!url}
            onChange={(e) => change(item.id, { url: e.target.value })} />
            {!url ? <small className={styles.invalid}>Nhập liên kết HTTPS có tên miền, không chứa thông tin đăng nhập.</small>
              : !official && <small className={styles.warning}>Liên kết ngoài dichvucong.gov.vn</small>}</td>
          <td>{item.custom && <button type="button" className={styles.danger}
            onClick={() => onChange(items.filter((entry) => entry.id !== item.id))}>Xóa</button>}</td>
        </tr>;
      })}</tbody>
    </table></div>
  </>;
}
