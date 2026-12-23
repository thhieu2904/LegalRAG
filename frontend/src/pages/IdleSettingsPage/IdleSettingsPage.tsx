import { useState } from 'react';
import { selectedProcedures } from '@/pages/IdleScreen/slides';
import { PreviewDialog, ProcedureSettings, SlidesSection, TimingSection, VideosSection } from './sections';
import { useIdleSettings } from './useIdleSettings';
import styles from './IdleSettingsPage.module.css';

export default function IdleSettingsPage() {
  const [preview, setPreview] = useState(false);
  const settings = useIdleSettings({ savedMessage: 'Đã lưu. Các trang đang mở nhận cấu hình mới trong khoảng 5 phút.' });
  const { config, message, busy, dirty, procedures, invalidProcedures, change, save } = settings;

  if (!config) {
    return <div className={styles.page}><h1>Màn chờ</h1>{message ? <p className={styles.error}>{message.text}</p> : <p>Đang tải…</p>}</div>;
  }

  return <div className={styles.page}>
    <div className={styles.header}>
      <h1>Màn chờ</h1>
      <div className={styles.actions}>
        <button type="button" disabled={invalidProcedures} onClick={() => setPreview(true)}>Xem trước</button>
        <button type="button" className={styles.primary} disabled={busy || !dirty || invalidProcedures} onClick={() => void save()}>
          {busy ? 'Đang lưu…' : dirty ? 'Lưu thay đổi' : 'Đã lưu'}
        </button>
      </div>
    </div>
    {message && <p className={message.error ? styles.error : styles.notice} role="status">{message.text}</p>}

    <TimingSection config={config} change={change} />
    <section className={styles.section}>
      <ProcedureSettings items={procedures} count={selectedProcedures(config).length}
        onChange={(items) => change({ procedures: items })} />
    </section>
    <SlidesSection {...settings} config={config} />
    <VideosSection {...settings} />
    {preview && <PreviewDialog config={config} onClose={() => setPreview(false)} />}
  </div>;
}
