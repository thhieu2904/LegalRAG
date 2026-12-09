import { useEffect, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { idleScreenService, type IdleConfig } from '@/services/idleScreenService';
import { IdleScreen } from './IdleScreen';

const CACHE_KEY = 'hcc.idle-screen.config';
const REFRESH_MS = 5 * 60 * 1000;

function cached(): IdleConfig | null {
  try {
    const value = JSON.parse(localStorage.getItem(CACHE_KEY) ?? 'null') as IdleConfig | null;
    return value && Array.isArray(value.slides) ? value : null;
  } catch {
    return null;
  }
}

/**
 * Route /man-cho. The Windows app opens it full screen when nobody has used the kiosk
 * for the admin's idle time, and reloads it each time so new settings apply.
 * ?preview=1 adds arrows for the admin page.
 */
export default function IdleScreenPage() {
  const [params] = useSearchParams();
  const preview = params.get('preview') === '1';
  const [config, setConfig] = useState<IdleConfig | null>(cached);
  const [offline, setOffline] = useState(false);
  const [loaded, setLoaded] = useState(false);

  useEffect(() => {
    let controller = new AbortController();
    const load = () => {
      controller.abort();
      controller = new AbortController();
      idleScreenService.publicConfig(controller.signal).then((state) => {
        setConfig(state.config);
        setOffline(false);
        try { localStorage.setItem(CACHE_KEY, JSON.stringify(state.config)); } catch { /* storage full or off */ }
      }).catch((error: unknown) => {
        if (controller.signal.aborted) return;
        console.warn('Idle screen config unavailable', error);
        setOffline(true);
      }).finally(() => setLoaded(true));
    };
    load();
    const timer = window.setInterval(load, REFRESH_MS);
    return () => { controller.abort(); window.clearInterval(timer); };
  }, []);

  useEffect(() => { document.title = 'Màn chờ · Trung tâm HCC Long Phú'; }, []);

  if (!config) {
    return <div style={{ position: 'fixed', inset: 0, display: 'grid', placeItems: 'center', fontSize: '1.5rem', color: '#657082' }}>
      {loaded ? 'Chạm màn hình để bắt đầu sử dụng' : 'Đang tải…'}
    </div>;
  }
  return <div style={{ position: 'fixed', inset: 0 }}><IdleScreen config={config} preview={preview} offline={offline && !preview} /></div>;
}
