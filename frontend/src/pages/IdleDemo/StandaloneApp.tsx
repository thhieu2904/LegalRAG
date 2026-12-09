import { useState } from 'react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { X } from 'lucide-react';
import { AdminLayout } from '@/layouts';
import KioskDemoPage from './KioskDemoPage';
import IdleAdminDemoPage from './IdleAdminDemoPage';
import { IdleScreen } from './IdleScreen';
import { loadConfig, PORTAL_PATH } from './idleConfig';
import portalShot from './shots/portal.jpg';
import portalFull from './shots/portal-full.jpg';
import chatShot from './shots/chat.jpg';

// One-file HTML for review (npm run build:idle-demo). Live pages become screenshots taken
// from the real portal and Chat AI, so the file opens straight from disk with no server.

const PREVIEW_IMAGES = { [PORTAL_PATH]: portalShot, '/chat?desktop=1': chatShot };
const TAB_IMAGES = { 0: portalFull, 2: chatShot };

type View = 'kiosk' | 'admin' | 'preview';

export default function StandaloneApp() {
  const [view, setView] = useState<View>('kiosk');
  // Remount on every switch so each view reads the latest saved config.
  const [visit, setVisit] = useState(0);
  const open = (next: View) => { setView(next); setVisit((v) => v + 1); };

  if (view === 'kiosk') {
    return <KioskDemoPage key={visit} tabImages={TAB_IMAGES} previewImages={PREVIEW_IMAGES} onOpenAdmin={() => open('admin')} />;
  }
  if (view === 'preview') {
    return (
      <div key={visit} style={{ position: 'fixed', inset: 0 }}>
        <IdleScreen config={loadConfig()} preview previewImages={PREVIEW_IMAGES} />
        <button type="button" onClick={() => open('admin')} aria-label="Đóng xem trước"
          style={{ position: 'fixed', top: 16, right: 16, zIndex: 10, display: 'flex', alignItems: 'center', gap: 6, padding: '8px 14px', font: 'inherit', fontWeight: 600, color: '#202936', background: '#fff', border: '1px solid #e3e7ec', borderRadius: 999, cursor: 'pointer' }}>
          <X size={18} aria-hidden="true" /> Đóng xem trước
        </button>
      </div>
    );
  }
  return (
    <MemoryRouter key={visit} initialEntries={['/demo/admin-man-cho']}>
      <Routes>
        <Route path="*" element={<AdminLayout />}>
          <Route path="*" element={<IdleAdminDemoPage onOpenPreview={() => open('preview')} onOpenKiosk={() => open('kiosk')} />} />
        </Route>
      </Routes>
    </MemoryRouter>
  );
}
