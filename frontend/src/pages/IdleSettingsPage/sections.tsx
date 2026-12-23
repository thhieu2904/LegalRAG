import { useEffect, useRef, useState, type ReactNode } from 'react';
import {
  newIdleId, TAB_NAMES,
  type FeatureIcon, type FeatureImage, type IdleConfig, type IdleVideo, type Procedure, type ProcedureGroup, type Slide, type TabName,
} from '@/services/idleScreenService';
import { PROCEDURE_GROUPS, isOfficialUrl, procedureUrl, buildFrames } from '@/pages/IdleScreen/slides';
import { QrCode } from '@/pages/IdleScreen/QrCode';
import { IdleScreen } from '@/pages/IdleScreen/IdleScreen';
import type { IdleSettings } from './useIdleSettings';
import styles from './IdleSettingsPage.module.css';

const KIND_LABEL: Record<Slide['kind'], string> = { qr: 'Bảng QR thủ tục', video: 'Video', feature: 'Giới thiệu tính năng' };
const ICONS: { id: FeatureIcon; label: string }[] = [
  { id: 'chat', label: 'Chat' }, { id: 'portal', label: 'Sổ tay' }, { id: 'dvc', label: 'Trụ sở' },
  { id: 'lookup', label: 'Tra cứu' }, { id: 'form', label: 'Biểu mẫu' },
];

const IMAGES: { id: FeatureImage; label: string }[] = [
  { id: '', label: 'Dùng biểu tượng' }, { id: 'chat', label: 'Chat AI' },
  { id: 'portal', label: 'Thủ tục thường gặp' }, { id: 'portal-full', label: 'Cổng Dịch vụ công' },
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

type Editor = Pick<IdleSettings, 'change' | 'changeSlide' | 'move' | 'videos'> & { config: IdleConfig };

export function TimingSection({ config, change }: Pick<Editor, 'config' | 'change'>) {
  return <section className={styles.section}>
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
  </section>;
}

/** hideChatImage: the picture shows the local Chat AI, which the lite edition does not have. */
export function SlidesSection({ config, change, changeSlide, move, videos, hideChatImage = false }: Editor & { hideChatImage?: boolean }) {
  const frameCount = buildFrames(config).length;
  return <section className={styles.section}>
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
                {IMAGES.filter((image) => !hideChatImage || image.id !== 'chat' || slide.image === 'chat')
                  .map((image) => <option key={image.id} value={image.id}>{image.label}</option>)}
              </select></label>
            <label className={styles.field}><span>Biểu tượng</span>
              <select value={slide.icon} onChange={(e) => changeSlide(index, { icon: e.target.value as FeatureIcon })}>
                {ICONS.map((icon) => <option key={icon.id} value={icon.id}>{icon.label}</option>)}
              </select></label>
          </div>
        </>}
      </li>)}
    </ol>
  </section>;
}

export function VideosSection({ videos, upload, setUpload, sendVideo, renameVideo, removeVideo }:
  Pick<IdleSettings, 'videos' | 'upload' | 'setUpload' | 'sendVideo' | 'renameVideo' | 'removeVideo'>) {
  return <section className={styles.section}>
    <h2>Video</h2>
    <p className={styles.hint}>MP4 hoặc WebM, tối đa 100 MB. Mọi video trong kho đều hiện ở tab Video hướng dẫn. Chọn video trong một slide để phát trên màn chờ.</p>
    <div className={styles.row}>
      <label className={styles.field}><span>Tệp video</span>
        <input key={videos.length} type="file" accept="video/mp4,video/webm" onChange={(e) => setUpload({ ...upload, file: e.target.files?.[0] ?? null })} /></label>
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
  </section>;
}

export function PreviewDialog({ config, onClose }: { config: IdleConfig; onClose: () => void }) {
  const dialog = useRef<HTMLDialogElement>(null);
  useEffect(() => { dialog.current?.showModal(); }, []);
  return <dialog ref={dialog} className={styles.preview} onClose={onClose} aria-label="Xem trước màn chờ">
    <IdleScreen config={config} preview />
    <button className={styles.closePreview} type="button" autoFocus onClick={() => dialog.current?.close()}>Đóng xem trước</button>
  </dialog>;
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

export function ProcedureSettings({ items, count, onChange, hideGroup = false, actions, rowActions }: {
  items: Procedure[];
  count: number;
  onChange: (items: Procedure[]) => void;
  /** The group is not shown on any public screen; the lite edition leaves it out. */
  hideGroup?: boolean;
  actions?: ReactNode;
  rowActions?: (item: Procedure) => ReactNode;
}) {
  const change = (id: string, values: Partial<Procedure>) => onChange(items.map((item) => item.id === id ? { ...item, ...values } : item));
  return <>
    <div className={styles.header}>
      <h2>Thủ tục niêm yết</h2>
      <div className={styles.actions}>
        <span>Đã chọn {count}/{items.length}</span>
        <button type="button" disabled={items.length >= 200} onClick={() => onChange([...items, {
          id: newIdleId('procedure'), name: '', group: 'civil', url: '', selected: true, custom: true,
        }])}>Thêm thủ tục</button>
        {actions}
      </div>
    </div>
    <p className={styles.hint}>Danh sách này dùng cho cả màn chờ và tab Thủ tục niêm yết.</p>
    <div className={styles.tableWrap}><table className={styles.table}>
      <thead><tr><th>Chọn</th><th>Mã QR</th><th>Tên</th>{!hideGroup && <th>Nhóm</th>}<th>Liên kết</th><th>Thao tác</th></tr></thead>
      <tbody>{items.map((item) => {
        const url = procedureUrl(item.url);
        return <tr key={item.id}>
          <td><input type="checkbox" checked={item.selected} aria-label={item.name || 'Chọn thủ tục'}
            onChange={(e) => change(item.id, { selected: e.target.checked })} /></td>
          <td>{url && <QrCode text={item.url.trim()} maxSize={62} label={'Mã QR ' + item.name} />}</td>
          <td><input value={item.name} maxLength={160} aria-label="Tên thủ tục" aria-invalid={!item.name.trim()}
            onChange={(e) => change(item.id, { name: e.target.value })} />
            {!item.name.trim() && <small className={styles.invalid}>Nhập tên thủ tục.</small>}</td>
          {!hideGroup && <td><select value={item.group} aria-label="Nhóm thủ tục" onChange={(e) => change(item.id, { group: e.target.value as ProcedureGroup })}>
            {PROCEDURE_GROUPS.map((group) => <option key={group.id} value={group.id}>{group.name}</option>)}
          </select></td>}
          <td><input type="url" value={item.url} maxLength={2000} aria-label="Liên kết thủ tục" aria-invalid={!url}
            onChange={(e) => change(item.id, { url: e.target.value })} />
            {!url ? <small className={styles.invalid}>Nhập liên kết HTTPS có tên miền, không chứa thông tin đăng nhập.</small>
              : !isOfficialUrl(item.url) && <small className={styles.warning}>Liên kết ngoài dichvucong.gov.vn: chỉ quét QR, chạm không mở</small>}</td>
          <td><div className={styles.actions}>
            {rowActions?.(item)}
            {item.custom && <button type="button" className={styles.danger}
              onClick={() => onChange(items.filter((entry) => entry.id !== item.id))}>Xóa</button>}
          </div></td>
        </tr>;
      })}</tbody>
    </table></div>
  </>;
}
