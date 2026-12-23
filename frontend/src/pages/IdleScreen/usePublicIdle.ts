import { useCallback, useEffect, useState } from 'react';
import { idleScreenService, type IdleConfig } from '@/services/idleScreenService';

const CACHE_KEY = 'hcc.idle-screen.config';
// The lite kiosk reads from this machine, so it can follow the admin app closely.
const REFRESH_MS = import.meta.env.VITE_LITE ? 5000 : 5 * 60 * 1000;

export function usePublicIdle<T>(read: (signal: AbortSignal) => Promise<T>, initial: () => T | null = () => null) {
  const [data, setData] = useState<T | null>(initial);
  const [status, setStatus] = useState<'loading' | 'ready' | 'offline'>('loading');
  const [attempt, setAttempt] = useState(0);
  const retry = useCallback(() => {
    setStatus('loading');
    setAttempt((value) => value + 1);
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    let reading = false;
    const load = async () => {
      if (reading) return;
      reading = true;
      try {
        const value = await read(controller.signal);
        if (controller.signal.aborted) return;
        setData((previous) => JSON.stringify(previous) === JSON.stringify(value) ? previous : value);
        setStatus('ready');
      } catch {
        if (!controller.signal.aborted) setStatus('offline');
      } finally {
        reading = false;
      }
    };
    void load();
    const timer = window.setInterval(() => void load(), REFRESH_MS);
    return () => { controller.abort(); window.clearInterval(timer); };
  }, [read, attempt]);

  return { data, status, retry };
}

function cachedConfig(): IdleConfig | null {
  try {
    const value = JSON.parse(localStorage.getItem(CACHE_KEY) ?? 'null') as IdleConfig | null;
    return value && Array.isArray(value.slides) && (value.procedures == null || Array.isArray(value.procedures)) ? value : null;
  } catch {
    return null;
  }
}

async function readConfig(signal: AbortSignal) {
  const { config } = await idleScreenService.publicConfig(signal);
  if (!Array.isArray(config?.slides) || (config.procedures != null && !Array.isArray(config.procedures))) {
    throw new Error('Cấu hình màn chờ không hợp lệ.');
  }
  if (!signal.aborted) {
    try { localStorage.setItem(CACHE_KEY, JSON.stringify(config)); } catch { /* storage unavailable */ }
  }
  return config;
}

export function usePublicConfig() {
  return usePublicIdle(readConfig, cachedConfig);
}
