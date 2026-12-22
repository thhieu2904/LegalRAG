import { useEffect } from 'react';
import { IdleScreen } from './IdleScreen';
import { FALLBACK_QR } from './slides';
import { usePublicConfig } from './usePublicIdle';
import type { IdleConfig } from '@/services/idleScreenService';

const fallback: IdleConfig = { enabled: true, idle_minutes: 2, ask_seconds: 20, procedures: null, slides: [FALLBACK_QR] };

export default function IdleScreenPage() {
  const { data, status } = usePublicConfig();
  useEffect(() => { document.title = 'Màn chờ · Trung tâm HCC Long Phú'; }, []);
  return <IdleScreen config={data ?? fallback} status={status === 'offline' && data ? 'Đang dùng cấu hình đã lưu' : undefined} />;
}
