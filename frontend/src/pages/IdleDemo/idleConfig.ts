import sampleVideoUrl from './shots/huong-dan-mau.webm?url';

// Demo-only storage. The real feature keeps this config in admin-service and the
// videos in MinIO; here everything stays in this browser so the demo needs no backend.

export type SlideKind = 'qr' | 'video' | 'feature';
export type QrLayout = 'groups' | 'all';

export interface QrSlide {
  id: string;
  kind: 'qr';
  enabled: boolean;
  title: string;
  layout: QrLayout;
  /** Seconds each page of the board stays on screen. */
  seconds: number;
  hiddenProcedures: string[];
}

export interface VideoSlide {
  id: string;
  kind: 'video';
  enabled: boolean;
  title: string;
  videoId: string | null;
  /** 0 = advance when the video ends. */
  maxSeconds: number;
  sound: boolean;
}

export interface FeatureSlide {
  id: string;
  kind: 'feature';
  enabled: boolean;
  title: string;
  description: string;
  points: string[];
  tabName: string;
  /** Same-origin page shown live (scaled down) as the illustration. Empty = icon only. */
  previewPath: string;
  icon: 'chat' | 'portal' | 'dvc' | 'lookup' | 'form';
  seconds: number;
}

export type Slide = QrSlide | VideoSlide | FeatureSlide;

export interface IdleConfig {
  enabled: boolean;
  idleSeconds: number;
  askSeconds: number;
  hintSeconds: number;
  slides: Slide[];
}

export const PORTAL_PATH = '/__portal/?desktop=1';

export const DEFAULT_CONFIG: IdleConfig = {
  enabled: true,
  idleSeconds: 120,
  askSeconds: 20,
  hintSeconds: 10,
  slides: [
    { id: 's-qr', kind: 'qr', enabled: true, title: 'Bảng niêm yết thủ tục', layout: 'groups', seconds: 20, hiddenProcedures: [] },
    { id: 's-video', kind: 'video', enabled: true, title: 'Tra cứu thủ tục và hỏi Chat AI', videoId: 'sample', maxSeconds: 0, sound: false },
    {
      id: 's-chat', kind: 'feature', enabled: true, title: 'Chat AI pháp luật',
      description: 'Hỏi bằng lời nói hoặc gõ chữ. AI trả lời dựa trên văn bản pháp luật và chỉ rõ nguồn trích dẫn.',
      points: ['Nói tiếng Việt, AI tự đọc câu trả lời', 'Gợi ý biểu mẫu và điền sẵn từ CCCD', 'Xem văn bản tham khảo ngay trong câu trả lời'],
      tabName: 'Chat AI', previewPath: '/chat?desktop=1', icon: 'chat', seconds: 12,
    },
    {
      id: 's-portal', kind: 'feature', enabled: true, title: 'Thủ tục thường gặp',
      description: 'Tìm nhanh 20 thủ tục hay làm nhất tại xã, xem giấy tờ cần chuẩn bị và cách thực hiện.',
      points: ['Tìm theo tên, có dấu hoặc không dấu', 'Chia theo nhóm Hộ tịch, Chứng thực, Kinh doanh, Đất đai', 'Mở thẳng trang thủ tục trên Cổng Dịch vụ công'],
      tabName: 'Văn bản thường gặp', previewPath: PORTAL_PATH, icon: 'portal', seconds: 12,
    },
    {
      id: 's-dvc', kind: 'feature', enabled: true, title: 'Nộp hồ sơ trực tuyến',
      description: 'Đăng nhập VNeID trên Cổng Dịch vụ công Quốc gia để nộp hồ sơ ngay tại kiosk.',
      points: ['Không cần xếp hàng chờ nộp giấy', 'Thông tin được xóa khi bạn rời kiosk', 'Tra cứu tiến độ ở tab Tra cứu hồ sơ'],
      tabName: 'Cổng Dịch vụ công', previewPath: '', icon: 'dvc', seconds: 10,
    },
  ],
};

const CONFIG_KEY = 'hcc.idle-demo.config';

export function loadConfig(): IdleConfig {
  try {
    const raw = localStorage.getItem(CONFIG_KEY);
    if (!raw) return DEFAULT_CONFIG;
    const parsed = JSON.parse(raw) as IdleConfig;
    return Array.isArray(parsed.slides) ? { ...DEFAULT_CONFIG, ...parsed } : DEFAULT_CONFIG;
  } catch {
    return DEFAULT_CONFIG;
  }
}

export function saveConfig(config: IdleConfig): void {
  localStorage.setItem(CONFIG_KEY, JSON.stringify(config));
}

export function isDemoConfigKey(key: string): boolean {
  return key === CONFIG_KEY;
}

export function newId(prefix: string): string {
  return `${prefix}-${Date.now().toString(36)}${Math.random().toString(36).slice(2, 6)}`;
}

// ---- Videos (IndexedDB, so a file uploaded on the admin page plays on the kiosk page) ----

export interface StoredVideo {
  id: string;
  name: string;
  size: number;
  duration: number;
  blob?: Blob;
  /** Built-in sample shipped with the demo (recorded from the real portal and Chat AI). */
  url?: string;
  builtin?: boolean;
}

const BUILTIN_VIDEOS: StoredVideo[] = [
  { id: 'sample', name: 'Tra cứu thủ tục và hỏi Chat AI (video mẫu)', size: 516_438, duration: 59.7, url: sampleVideoUrl, builtin: true },
];

const DB_NAME = 'hcc-idle-demo';
const STORE = 'videos';

function openDb(): Promise<IDBDatabase> {
  return new Promise((resolve, reject) => {
    const request = indexedDB.open(DB_NAME, 1);
    request.onupgradeneeded = () => request.result.createObjectStore(STORE, { keyPath: 'id' });
    request.onsuccess = () => resolve(request.result);
    request.onerror = () => reject(request.error);
  });
}

async function run<T>(mode: IDBTransactionMode, work: (store: IDBObjectStore) => IDBRequest<T>): Promise<T> {
  const db = await openDb();
  return new Promise((resolve, reject) => {
    const request = work(db.transaction(STORE, mode).objectStore(STORE));
    request.onsuccess = () => resolve(request.result);
    request.onerror = () => reject(request.error);
  });
}

export async function listVideos(): Promise<StoredVideo[]> {
  const stored = await run<StoredVideo[]>('readonly', (s) => s.getAll() as IDBRequest<StoredVideo[]>).catch(() => []);
  return [...BUILTIN_VIDEOS, ...stored];
}

export async function getVideo(id: string): Promise<StoredVideo | undefined> {
  return BUILTIN_VIDEOS.find((v) => v.id === id)
    ?? run<StoredVideo | undefined>('readonly', (s) => s.get(id) as IDBRequest<StoredVideo | undefined>);
}

export function videoSource(video: StoredVideo): { src: string; revoke?: () => void } {
  if (video.url) return { src: video.url };
  const src = URL.createObjectURL(video.blob!);
  return { src, revoke: () => URL.revokeObjectURL(src) };
}
export const putVideo = (video: StoredVideo) => run('readwrite', (s) => s.put(video));
export const deleteVideo = (id: string) => run('readwrite', (s) => s.delete(id));

export function readDuration(file: Blob): Promise<number> {
  return new Promise((resolve) => {
    const url = URL.createObjectURL(file);
    const probe = document.createElement('video');
    probe.preload = 'metadata';
    probe.onloadedmetadata = () => { resolve(Number.isFinite(probe.duration) ? probe.duration : 0); URL.revokeObjectURL(url); };
    probe.onerror = () => { resolve(0); URL.revokeObjectURL(url); };
    probe.src = url;
  });
}

export function formatDuration(seconds: number): string {
  const s = Math.round(seconds);
  return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`;
}
