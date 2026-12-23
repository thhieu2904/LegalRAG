import { useEffect, useRef, useState } from 'react';
import { idleError, type IdleConfig, type Procedure } from '@/services/idleScreenService';
import { PROCEDURES, selectedProcedures } from '@/pages/IdleScreen/slides';
import { PreviewDialog, ProcedureSettings, SlidesSection, TimingSection, VideosSection } from '@/pages/IdleSettingsPage/sections';
import { useIdleSettings } from '@/pages/IdleSettingsPage/useIdleSettings';
import page from '@/pages/IdleSettingsPage/IdleSettingsPage.module.css';
import { liteAdminService, needsReprint, type Health } from './adminService';
import styles from './AdminApp.module.css';

declare global {
  interface Window {
    /** Read by the Windows app before it closes. */
    hccUnsaved?: boolean;
  }
}

const TABS = [
  { id: 'procedures', label: 'Thủ tục và mã QR' },
  { id: 'videos', label: 'Video hướng dẫn' },
  { id: 'idle', label: 'Màn chờ' },
] as const;

const HEALTH_TEXT: Partial<Record<Health, string>> = {
  Recovered: 'Tệp cấu hình bị hỏng hoặc bị mất. Đang dùng bản lưu gần nhất. Hãy xem lại nội dung rồi bấm Lưu.',
  Damaged: 'Tệp cấu hình bị hỏng và không còn bản lưu. Đang dùng nội dung mặc định. Hãy xem lại rồi bấm Lưu.',
};

// QR images are named after saved procedures, so the built-in list is saved in full.
const withProcedures = (config: IdleConfig): IdleConfig => ({ ...config, procedures: config.procedures ?? PROCEDURES });

export default function AdminApp() {
  const settings = useIdleSettings({ savedMessage: 'Đã lưu. App ngoài màn hình tự cập nhật sau vài giây.', prepare: withProcedures });
  const { config, version, message, busy, dirty, procedures, invalidProcedures, upload, change, save, setMessage } = settings;
  const [tab, setTab] = useState<(typeof TABS)[number]['id']>('procedures');
  const [preview, setPreview] = useState(false);
  const [health, setHealth] = useState<Health>('Ok');
  const [qrProgress, setQrProgress] = useState<string | null>(null);
  const [reprint, setReprint] = useState<string[]>([]);
  const saved = useRef<Procedure[]>([]);
  const pending = dirty || version === 0 || health !== 'Ok';
  const canSave = pending && !busy && !qrProgress && !invalidProcedures;

  useEffect(() => { document.title = 'Quản trị · Trung tâm HCC Long Phú'; }, []);
  useEffect(() => { window.hccUnsaved = dirty || upload.progress !== null; }, [dirty, upload.progress]);

  const refreshQr = async (items: Procedure[]) => {
    try {
      await liteAdminService.refreshQr(items, (done, total) => setQrProgress(`Đang tạo ảnh QR ${done + 1}/${total}…`));
    } catch (error) {
      setMessage({ text: idleError(error, 'Đã lưu nhưng chưa tạo đủ ảnh QR. Bấm Lưu lại.'), error: true });
    } finally {
      setQrProgress(null);
    }
  };

  // Once, after the first load: prepare a new folder, show damage and draw images someone deleted.
  const loaded = config !== null;
  const startup = useRef(false);
  useEffect(() => {
    if (!loaded || startup.current) return;
    startup.current = true;
    void liteAdminService.health().then(async (state) => {
      setHealth(state);
      if (state !== 'New' || version > 0) return;
      // First use: save the built-in list so that its QR images are ready.
      const first = await save();
      if (!first?.procedures) return;
      saved.current = first.procedures;
      setHealth('Ok');
      await refreshQr(first.procedures);
      setMessage({ text: 'Đã tạo sẵn thư mục dữ liệu và ảnh QR cho các thủ tục.', error: false });
    }).catch(() => undefined);
    if (version > 0) {
      saved.current = procedures;
      void refreshQr(procedures);
    }
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [loaded]);

  if (!config) {
    return <div className={styles.shell}>{message ? <p className={page.error}>{message.text}</p> : <p>Đang tải…</p>}</div>;
  }

  const onSave = async () => {
    const state = await save();
    if (!state?.procedures) return;
    const changed = needsReprint(saved.current, state.procedures);
    setReprint((names) => [...new Set([...names, ...changed])]);
    saved.current = state.procedures;
    setHealth('Ok');
    await refreshQr(state.procedures);
  };
  const openFolder = async () => {
    try { await liteAdminService.openQrFolder(); }
    catch (error) { setMessage({ text: idleError(error, 'Chưa mở được thư mục QR.'), error: true }); }
  };
  const savedItem = (item: Procedure) => saved.current.some((old) => old.id === item.id && old.name === item.name.trim() && old.url === item.url.trim());

  return <div className={styles.shell}>
    <header className={styles.bar}>
      <nav aria-label="Mục quản trị">
        {TABS.map((item) => <button key={item.id} type="button" aria-current={tab === item.id ? 'page' : undefined} onClick={() => setTab(item.id)}>{item.label}</button>)}
      </nav>
      <div className={styles.save}>
        <span role="status">{qrProgress ?? (dirty ? 'Có thay đổi chưa lưu' : '')}</span>
        <button type="button" className={styles.primary} disabled={!canSave} onClick={() => void onSave()}>{busy ? 'Đang lưu…' : pending ? 'Lưu thay đổi' : 'Đã lưu'}</button>
      </div>
    </header>

    <main className={page.page}>
      {HEALTH_TEXT[health] && <p className={page.error} role="alert">{HEALTH_TEXT[health]}</p>}
      {message && <p className={message.error ? page.error : page.notice} role="status">{message.text}</p>}
      {reprint.length > 0 && <div className={styles.reprint} role="alert">
        <p><strong>Cần in lại mã QR đã dán:</strong> {reprint.join('; ')}.</p>
        <button type="button" onClick={() => setReprint([])}>Đã in lại</button>
      </div>}
      {invalidProcedures && tab !== 'procedures' && <p className={page.error}>Mục Thủ tục có dòng chưa hợp lệ nên chưa lưu được.</p>}

      {tab === 'procedures' && <section className={page.section}>
        <ProcedureSettings hideGroup items={procedures} count={selectedProcedures(config).length} onChange={(items) => change({ procedures: items })}
          actions={<button type="button" onClick={() => void openFolder()}>Mở thư mục QR</button>}
          rowActions={(item) => !qrProgress && savedItem(item)
            ? <a className={page.secondary} href={liteAdminService.qrFileUrl(item.id)}>Tải ảnh</a>
            : <button type="button" disabled title="Bấm Lưu để tạo ảnh QR">Tải ảnh</button>} />
      </section>}
      {tab === 'videos' && <VideosSection {...settings} />}
      {tab === 'idle' && <>
        <TimingSection config={config} change={change} />
        <SlidesSection {...settings} config={config} hideChatImage />
        <button type="button" onClick={() => setPreview(true)}>Xem trước màn chờ</button>
      </>}
    </main>
    {preview && <PreviewDialog config={config} onClose={() => setPreview(false)} />}
  </div>;
}
