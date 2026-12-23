import { apiClient } from '@/services/api/client';
import type { Procedure } from '@/services/idleScreenService';
import { qrImage } from './qrImage';

const QR = '/admin/idle-screen/qr';

export type Health = 'Ok' | 'New' | 'Recovered' | 'Damaged' | 'MissingFolder' | 'Busy';

export const liteAdminService = {
  async health() {
    return (await apiClient.get<{ health: Health }>('/admin/idle-screen/status')).data.health;
  },
  qrFileUrl: (id: string) => `${QR}/${encodeURIComponent(id)}/file`,
  async openQrFolder() {
    await apiClient.post(`${QR}/open-folder`);
  },
  /** Draws every missing or outdated QR image of the saved procedures. */
  async refreshQr(procedures: Procedure[], onProgress: (done: number, total: number) => void) {
    const { stale } = (await apiClient.get<{ stale: string[] }>(QR)).data;
    for (const [index, id] of stale.entries()) {
      onProgress(index, stale.length);
      const item = procedures.find((procedure) => procedure.id === id);
      if (item) await apiClient.put(`${QR}/${encodeURIComponent(id)}`, { name: item.name, url: item.url, png: qrImage(item.name, item.url) });
    }
    return stale.length;
  },
};

/** Names of procedures whose printed code no longer matches after a save. */
export function needsReprint(before: Procedure[], after: Procedure[]): string[] {
  const old = new Map(before.map((item) => [item.id, item]));
  return after.filter((item) => {
    const previous = old.get(item.id);
    return previous && (previous.url !== item.url || previous.name !== item.name);
  }).map((item) => item.name);
}
