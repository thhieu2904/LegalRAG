import axios from 'axios';
import { apiClient } from '@/services/api/client';

export type CleanupBlock = 'forms' | 'external' | 'chat';
export type FormSort = 'name' | 'session' | 'size' | 'last_modified';

export interface CleanupSettings {
  block: CleanupBlock;
  version: number;
  enabled: boolean;
  times: string[];
  directory: string | null;
  include_subdirectories: boolean;
}

export interface CleanupAgent {
  last_seen: string;
  online: boolean;
  validation: 'valid' | 'invalid' | null;
  file_count: number | null;
  reason: string | null;
}

export interface CleanupForm {
  path: string;
  name: string;
  session: string | null;
  size: number;
  last_modified: string | null;
}

export interface CleanupLog {
  id: string;
  path: string | null;
  status: string;
  count: number | null;
  reason: string | null;
  source: 'admin' | 'schedule';
  created_at: string;
  is_summary: boolean;
  summary: Record<string, number> | null;
}

export interface Page<T> {
  items: T[];
  total: number;
  page: number;
  page_size: number;
}

export interface CleanupRun {
  id: string;
  status: string;
  summary: Record<string, number> | null;
  finished_at: string | null;
}

const prefix = '/admin/cleanup';

export function cleanupError(error: unknown, fallback: string): string {
  if (axios.isAxiosError<{ detail?: unknown }>(error)) {
    const detail = error.response?.data?.detail;
    if (typeof detail === 'string') return detail;
  }
  return fallback;
}

export const cleanupService = {
  async settings(signal?: AbortSignal) {
    return (await apiClient.get<{ settings: Record<CleanupBlock, CleanupSettings>; agent: CleanupAgent | null }>(
      `${prefix}/settings`, { signal })).data;
  },
  async save(settings: CleanupSettings) {
    return (await apiClient.put<{ settings: CleanupSettings }>(`${prefix}/settings/${settings.block}`, settings)).data;
  },
  async forms(params: { page: number; search: string; sort: FormSort; order: 'asc' | 'desc' }, signal?: AbortSignal) {
    return (await apiClient.get<Page<CleanupForm>>(`${prefix}/forms`, { params, signal })).data;
  },
  async preview(key: string) {
    return (await apiClient.get<{ html: string }>(`${prefix}/forms/preview`, { params: { key } })).data;
  },
  async remove(keys: string[]) {
    return (await apiClient.post<{ id: string }>(`${prefix}/forms/delete`, { keys })).data;
  },
  async run(block: 'external' | 'chat') {
    return (await apiClient.post<{ id: string }>(`${prefix}/run/${block}`)).data;
  },
  async logs(block: CleanupBlock, page: number, signal?: AbortSignal) {
    return (await apiClient.get<Page<CleanupLog>>(`${prefix}/logs`, { params: { block, page }, signal })).data;
  },
  async chat() {
    return (await apiClient.get<{ sessions: number; queries: number }>(`${prefix}/chat`)).data;
  },
  async status(id: string) {
    return (await apiClient.get<CleanupRun>(`${prefix}/runs/${id}`)).data;
  },
  async wait(id: string) {
    for (let attempt = 0; attempt < 60; attempt += 1) {
      const result = await this.status(id);
      if (result.status !== 'pending' && result.status !== 'running') return result;
      await new Promise((resolve) => window.setTimeout(resolve, 1000));
    }
    return { id, status: 'running', summary: null, finished_at: null };
  },
};
