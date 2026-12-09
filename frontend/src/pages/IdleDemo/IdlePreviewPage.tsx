import { useEffect, useState } from 'react';
import { IdleScreen } from './IdleScreen';
import { loadConfig } from './idleConfig';

/** Full-window preview opened from the admin page: arrows to step through slides. */
export default function IdlePreviewPage() {
  const [config, setConfig] = useState(loadConfig);
  useEffect(() => {
    const onStorage = () => setConfig(loadConfig());
    window.addEventListener('storage', onStorage);
    return () => window.removeEventListener('storage', onStorage);
  }, []);
  return <div style={{ position: 'fixed', inset: 0 }}><IdleScreen config={config} preview /></div>;
}
