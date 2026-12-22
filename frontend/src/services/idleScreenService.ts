import axios from 'axios';
import { ADMIN_SERVICE_URL, apiClient } from '@/services/api/client';

// Mirrors admin-service/src/idle/models.py.
export const TAB_NAMES = ['Văn bản thường gặp', 'Cổng Dịch vụ công', 'Chat AI', 'Tra cứu hồ sơ', 'Thủ tục niêm yết', 'Video hướng dẫn'] as const;
export type TabName = (typeof TAB_NAMES)[number];
export type FeatureIcon = 'chat' | 'portal' | 'dvc' | 'lookup' | 'form';

export type FeatureImage = '' | 'chat' | 'portal' | 'portal-full';
export type ProcedureGroup = 'civil' | 'certification' | 'business' | 'land';

export interface Procedure {
  id: string;
  name: string;
  group: ProcedureGroup;
  url: string;
  selected: boolean;
  custom: boolean;
}

export interface QrSlide {
  id: string;
  kind: 'qr';
  enabled: boolean;
  title: string;
  /** Seconds the board (all procedures on one page) stays on screen. */
  seconds: number;
}

export interface VideoSlide {
  id: string;
  kind: 'video';
  enabled: boolean;
  title: string;
  video_id: string | null;
  /** 0 = advance when the video ends. */
  max_seconds: number;
  sound: boolean;
}

export interface FeatureSlide {
  id: string;
  kind: 'feature';
  enabled: boolean;
  title: string;
  description: string;
  points: string[];
  tab_name: TabName;
  icon: FeatureIcon;
  image: FeatureImage;
  seconds: number;
}

export type Slide = QrSlide | VideoSlide | FeatureSlide;

export interface IdleConfig {
  enabled: boolean;
  idle_minutes: number;
  ask_seconds: number;
  slides: Slide[];
  procedures: Procedure[] | null;
}

export interface IdleConfigState {
  /** 0 = never saved; the service returns its defaults. */
  version: number;
  updated_at: string | null;
  config: IdleConfig;
}

export interface PublicIdleVideo {
  id: string;
  name: string;
  content_type: string;
}

export interface IdleVideo extends PublicIdleVideo {
  size: number;
  created_at: string;
}

export const MAX_VIDEO_BYTES = 100 * 1024 * 1024;

export function videoUrl(id: string): string {
  return `${ADMIN_SERVICE_URL.replace(/\/$/, '')}/idle-screen/videos/${encodeURIComponent(id)}`;
}

export function idleError(error: unknown, fallback: string): string {
  if (axios.isAxiosError<{ detail?: unknown }>(error)) {
    const detail = error.response?.data?.detail;
    if (typeof detail === 'string') return detail;
    if (Array.isArray(detail)) return 'Có ô nhập chưa hợp lệ. Kiểm tra số giây, số phút và tiêu đề.';
  }
  return fallback;
}

export function newIdleId(kind: Slide['kind'] | 'procedure'): string {
  return `${kind}-${Date.now().toString(36)}${Math.random().toString(36).slice(2, 6)}`;
}

export const idleScreenService = {
  /** Public feed read by the kiosk's idle page (no admin login). */
  async publicConfig(signal?: AbortSignal) {
    return (await axios.get<IdleConfigState>(`${ADMIN_SERVICE_URL}/idle-screen/config`, { signal, timeout: 10000 })).data;
  },
  async publicVideos(signal?: AbortSignal) {
    return (await axios.get<{ items: PublicIdleVideo[] }>(`${ADMIN_SERVICE_URL}/idle-screen/videos`, { signal, timeout: 10000 })).data.items;
  },
  async config(signal?: AbortSignal) {
    return (await apiClient.get<IdleConfigState>('/admin/idle-screen/config', { signal })).data;
  },
  async save(version: number, config: IdleConfig) {
    return (await apiClient.put<IdleConfigState>('/admin/idle-screen/config', { version, config })).data;
  },
  async videos(signal?: AbortSignal) {
    return (await apiClient.get<{ items: IdleVideo[] }>('/admin/idle-screen/videos', { signal })).data.items;
  },
  async upload(file: File, name: string, onProgress?: (fraction: number) => void) {
    const form = new FormData();
    form.append('file', file);
    if (name.trim()) form.append('name', name.trim());
    return (await apiClient.post<IdleVideo>('/admin/idle-screen/videos', form, {
      headers: { 'Content-Type': 'multipart/form-data' },
      timeout: 10 * 60 * 1000,
      onUploadProgress: (event) => { if (event.total) onProgress?.(event.loaded / event.total); },
    })).data;
  },
  async rename(id: string, name: string) {
    return (await apiClient.patch<IdleVideo>(`/admin/idle-screen/videos/${id}`, { name })).data;
  },
  async remove(id: string) {
    await apiClient.delete(`/admin/idle-screen/videos/${id}`);
  },
};
