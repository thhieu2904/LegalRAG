import { useEffect, useRef, useState } from 'react';
import type { FormEvent, ReactNode } from 'react';
import {
  cleanupError, cleanupService, type CleanupAgent, type CleanupBlock, type CleanupForm,
  type CleanupLog, type CleanupRun, type CleanupSettings, type FormSort, type Page,
} from '@/services/admin/cleanupService';
import styles from './CleanupPage.module.css';

const dateFormat = new Intl.DateTimeFormat('vi-VN', {
  timeZone: 'Asia/Ho_Chi_Minh', dateStyle: 'short', timeStyle: 'medium',
});
const statuses: Record<string, string> = {
  deleting: 'Đang xóa', deleted: 'Đã xóa', skipped: 'Bỏ qua', error: 'Lỗi', done: 'Hoàn tất',
  failed: 'Có lỗi', canceled: 'Đã hủy', interrupted: 'Gián đoạn', merged: 'Đã gộp',
};
const summaryLabels: Record<string, string> = {
  deleted: 'đã xóa', skipped: 'bỏ qua', error: 'lỗi', sessions: 'phiên', queries: 'câu hỏi',
};
const sortColumns: { key: FormSort; label: string }[] = [
  { key: 'name', label: 'Tên tệp' }, { key: 'session', label: 'Phiên' },
  { key: 'size', label: 'Dung lượng' }, { key: 'last_modified', label: 'Ngày tạo' },
];

function timeLabel(value: string | null) {
  return value ? dateFormat.format(new Date(value)) : '—';
}

// Postgres jsonb reorders keys, so follow the order of summaryLabels.
function summaryText(summary: Record<string, number>) {
  return Object.keys(summaryLabels).filter((key) => key in summary)
    .map((key) => `${summary[key]} ${summaryLabels[key]}`).join(' · ');
}

function byteLabel(bytes: number) {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toLocaleString('vi-VN', { maximumFractionDigits: 1 })} KB`;
  return `${(bytes / (1024 * 1024)).toLocaleString('vi-VN', { maximumFractionDigits: 1 })} MB`;
}

function Paging({ page, total, pageSize, setPage }: {
  page: number; total: number; pageSize: number; setPage: (page: number) => void;
}) {
  const last = Math.max(1, Math.ceil(total / pageSize));
  return <div className={styles.paging}>
    <span>Trang {page}/{last} · {total} mục</span>
    <button type="button" disabled={page <= 1} onClick={() => setPage(page - 1)}>Trang trước</button>
    <button type="button" disabled={page >= last} onClick={() => setPage(page + 1)}>Trang sau</button>
  </div>;
}

function RunLogs({ block, refresh }: { block: CleanupBlock; refresh: number }) {
  const [open, setOpen] = useState(false);
  const [page, setPage] = useState(1);
  const [data, setData] = useState<Page<CleanupLog> | null>(null);
  const [error, setError] = useState('');
  const [reload, setReload] = useState(0);
  useEffect(() => {
    if (!open) return;
    const controller = new AbortController();
    cleanupService.logs(block, page, controller.signal).then((result) => {
      setData(result);
      setError('');
    }).catch((problem: unknown) => {
      if (!controller.signal.aborted) setError(cleanupError(problem, 'Không tải được nhật ký.'));
    });
    return () => controller.abort();
  }, [block, open, page, refresh, reload]);

  return <details className={styles.logs} onToggle={(event) => setOpen(event.currentTarget.open)}>
    <summary>Nhật ký</summary>
    <div className={styles.toolbar}>
      <span>Giờ Việt Nam · Lưu 90 ngày</span>
      <button type="button" onClick={() => setReload((value) => value + 1)}>Làm mới nhật ký</button>
    </div>
    {error && <p className={styles.error} role="alert">{error}</p>}
    {!error && data && (data.items.length ? <>
      <div className={styles.tableWrap}><table className={styles.logTable}>
        <thead><tr><th>Thời gian</th><th>Nguồn</th><th>Kết quả</th><th>Tệp, phiên hoặc lý do</th></tr></thead>
        <tbody>{data.items.map((item) => <tr key={item.id}>
          <td>{timeLabel(item.created_at)}</td><td>{item.source === 'schedule' ? 'Tự động' : 'Admin'}</td>
          <td>{statuses[item.status] ?? item.status}</td>
          <td>{item.path && <div className={styles.path}>{item.path}</div>}
            {item.count !== null && <div>{item.count} câu hỏi</div>}
            {item.reason && <div>{item.reason}</div>}
            {item.is_summary && item.summary && <div>{summaryText(item.summary)
              || (item.status === 'done' && 'Không có tệp để xóa.')}</div>}
          </td>
        </tr>)}</tbody>
      </table></div>
      <Paging page={page} total={data.total} pageSize={data.page_size} setPage={setPage} />
    </> : <p>Chưa có nhật ký.</p>)}
  </details>;
}

function Schedule({ settings, save }: { settings: CleanupSettings; save: (settings: CleanupSettings) => Promise<void> }) {
  const [enabled, setEnabled] = useState(settings.enabled);
  const [times, setTimes] = useState(settings.times);
  const [newTime, setNewTime] = useState('');
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');
  const submit = async (event: FormEvent) => {
    event.preventDefault();
    setSaving(true);
    setError('');
    try {
      await save({ ...settings, enabled, times: newTime ? [...times, newTime] : times });
    } catch (problem) {
      setError(cleanupError(problem, 'Không lưu được lịch.'));
    } finally {
      setSaving(false);
    }
  };
  return <form className={styles.schedule} onSubmit={(event) => void submit(event)} aria-label={`Lịch ${settings.block}`}>
    <label><input type="checkbox" checked={enabled} onChange={(event) => setEnabled(event.target.checked)} /> Tự xóa hằng ngày lúc</label>
    <div className={styles.times}>{times.map((value) => <span key={value}>{value}
      <button type="button" aria-label={`Bỏ giờ ${value}`} onClick={() => setTimes(times.filter((entry) => entry !== value))}>×</button>
    </span>)}</div>
    <input type="time" aria-label="Giờ dọn mới" value={newTime} onChange={(event) => setNewTime(event.target.value)} />
    <button type="button" disabled={!newTime || times.includes(newTime)} onClick={() => {
      setTimes([...times, newTime].sort());
      setNewTime('');
    }}>Thêm giờ</button>
    <button type="submit" disabled={saving}>Lưu lịch</button>
    {error && <span className={styles.error} role="alert">{error}</span>}
  </form>;
}

function Preview({ name, html, close }: { name: string; html: string | null; close: () => void }) {
  const dialog = useRef<HTMLDialogElement>(null);
  useEffect(() => { dialog.current?.showModal(); }, []);
  return <dialog ref={dialog} className={styles.preview} onCancel={close}>
    <div className={styles.sectionHeader}><h3>{name}</h3><button type="button" autoFocus onClick={close}>Đóng</button></div>
    {html === null ? <p role="alert">Không xem trước được.</p> : <iframe title={`Nội dung ${name}`} sandbox=""
      srcDoc={`<meta charset="utf-8"><meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src data:; style-src 'unsafe-inline'; form-action 'none'; base-uri 'none'"><style>body{font:16px/1.5 sans-serif;padding:1rem;overflow-wrap:anywhere}table{max-width:100%}img{max-width:100%}</style>${html}`} />}
  </dialog>;
}

function Forms({ settings, save }: { settings: CleanupSettings; save: (settings: CleanupSettings) => Promise<void> }) {
  const [page, setPage] = useState(1);
  const [search, setSearch] = useState('');
  const [sort, setSort] = useState<FormSort>('last_modified');
  const [order, setOrder] = useState<'asc' | 'desc'>('desc');
  const [data, setData] = useState<Page<CleanupForm> | null>(null);
  const [selected, setSelected] = useState<string[]>([]);
  const [busy, setBusy] = useState(false);
  const [previewBusy, setPreviewBusy] = useState(false);
  const [refresh, setRefresh] = useState(0);
  const [listError, setListError] = useState('');
  const [notice, setNotice] = useState<{ error: boolean; text: string } | null>(null);
  const [preview, setPreview] = useState<{ name: string; html: string | null } | null>(null);

  useEffect(() => {
    const controller = new AbortController();
    cleanupService.forms({ page, search, sort, order }, controller.signal).then((result) => {
      const last = Math.max(1, Math.ceil(result.total / result.page_size));
      if (page > last) setPage(last);
      setData(result);
      setListError('');
    }).catch((problem: unknown) => {
      if (!controller.signal.aborted) {
        setData(null);
        setListError(cleanupError(problem, 'Không tải được danh sách biểu mẫu.'));
      }
    });
    return () => controller.abort();
  }, [page, search, sort, order, refresh]);

  const show = async (item: CleanupForm) => {
    setPreviewBusy(true);
    try {
      const result = await cleanupService.preview(item.path);
      setPreview({ name: item.name, html: result.html });
    } catch {
      setPreview({ name: item.name, html: null });
    } finally {
      setPreviewBusy(false);
    }
  };
  const remove = async (keys: string[]) => {
    setBusy(true);
    setNotice(null);
    try {
      const { id } = await cleanupService.remove(keys);
      const run = await cleanupService.wait(id);
      if (run.status === 'done') setNotice({ error: false, text: `Đã xóa ${run.summary?.deleted ?? keys.length} tệp.` });
      else if (run.status === 'running') setNotice({ error: false, text: 'Lượt xóa vẫn đang chạy. Xem tiến độ trong nhật ký.' });
      else setNotice({ error: true, text: 'Lượt xóa có lỗi. Xem chi tiết trong nhật ký.' });
    } catch (problem) {
      setNotice({ error: true, text: cleanupError(problem, 'Không gửi được lượt xóa.') });
    } finally {
      setSelected([]);
      setBusy(false);
      setRefresh((value) => value + 1);
    }
  };

  const switchPage = (next: number) => { setPage(next); setSelected([]); };
  const keys = data?.items.map((item) => item.path) ?? [];
  const allSelected = keys.length > 0 && keys.every((key) => selected.includes(key));
  return <section className={styles.section} aria-labelledby="cleanup-forms">
    <h2 id="cleanup-forms">Form trong hệ thống</h2>
    <div className={styles.toolbar}>
      <label className={styles.search}>Tìm biểu mẫu<input type="search" value={search} placeholder="Tên tệp hoặc phiên" onChange={(event) => {
        setSearch(event.target.value); switchPage(1);
      }} /></label>
      <button type="button" onClick={() => setRefresh((value) => value + 1)}>Làm mới</button>
      <button type="button" className={styles.danger} disabled={!selected.length || busy}
        onClick={() => void remove(selected)}>Xóa đã chọn{selected.length ? ` (${selected.length})` : ''}</button>
    </div>
    {notice && <p role={notice.error ? 'alert' : 'status'} className={notice.error ? styles.error : styles.success}>{notice.text}</p>}
    {listError && <p className={styles.error} role="alert">{listError}</p>}
    {!listError && (data ? <>
      {data.items.length ? <div className={styles.tableWrap}><table className={styles.formsTable}>
        <thead><tr><th><input type="checkbox" aria-label="Chọn cả trang" checked={allSelected} disabled={busy}
          onChange={() => setSelected(allSelected ? [] : keys)} /></th>
          {sortColumns.map((column) => <th key={column.key} aria-sort={sort === column.key ? (order === 'asc' ? 'ascending' : 'descending') : 'none'}>
            <button type="button" className={styles.sort} onClick={() => {
              setOrder(sort === column.key && order === 'asc' ? 'desc' : 'asc'); setSort(column.key); switchPage(1);
            }}>{column.label} {sort === column.key && <span aria-hidden="true">{order === 'asc' ? '↑' : '↓'}</span>}</button>
          </th>)}<th>Thao tác</th>
        </tr></thead>
        <tbody>{data.items.map((item) => <tr key={item.path}>
          <td><input type="checkbox" aria-label={`Chọn ${item.name}`} checked={selected.includes(item.path)} disabled={busy}
            onChange={() => setSelected((previous) => previous.includes(item.path) ? previous.filter((key) => key !== item.path) : [...previous, item.path])} /></td>
          <td className={styles.path} title={item.path}>{item.name}</td><td>{item.session ?? '—'}</td>
          <td>{byteLabel(item.size)}</td><td>{timeLabel(item.last_modified)}</td>
          <td><div className={styles.actions}>
            <button type="button" disabled={previewBusy} onClick={() => void show(item)}>Xem</button>
            <button type="button" className={styles.danger} disabled={busy} onClick={() => void remove([item.path])}>Xóa</button>
          </div></td>
        </tr>)}</tbody>
      </table></div> : <p>{search ? 'Không tìm thấy tệp phù hợp.' : 'Chưa có biểu mẫu.'}</p>}
      <Paging page={page} total={data.total} pageSize={data.page_size} setPage={switchPage} />
    </> : <p role="status">Đang tải biểu mẫu…</p>)}
    <Schedule key={settings.version} settings={settings} save={save} />
    <RunLogs block="forms" refresh={refresh} />
    {preview && <Preview {...preview} close={() => setPreview(null)} />}
  </section>;
}

function externalNotice(run: CleanupRun, online: boolean) {
  if (run.status === 'pending') return online ? 'Đã gửi lượt xóa cho app.' : 'Sẽ chạy khi mở app';
  if (run.status === 'running') return 'App đang xóa…';
  if (run.status === 'done' || run.status === 'failed') return `Đã xóa ${run.summary?.deleted ?? 0} tệp, `
    + `bỏ qua ${run.summary?.skipped ?? 0}, lỗi ${run.summary?.error ?? 0}.`;
  return `${statuses[run.status] ?? run.status}. Xem nhật ký.`;
}

function External({ settings, agent, save }: {
  settings: CleanupSettings; agent: CleanupAgent | null; save: (settings: CleanupSettings) => Promise<void>;
}) {
  const [directory, setDirectory] = useState(settings.directory ?? '');
  const [subdirectories, setSubdirectories] = useState(settings.include_subdirectories);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [lastRun, setLastRun] = useState<CleanupRun | null>(null);
  const [refresh, setRefresh] = useState(0);
  const runId = lastRun && (lastRun.status === 'pending' || lastRun.status === 'running') ? lastRun.id : null;
  useEffect(() => {
    if (!runId) return;
    let active = true;
    const timer = window.setInterval(() => {
      cleanupService.status(runId).then((result) => {
        if (!active) return;
        setLastRun(result);
        if (result.finished_at) setRefresh((value) => value + 1);
      }).catch(() => { /* The page already reports a lost connection. */ });
    }, 5000);
    return () => { active = false; window.clearInterval(timer); };
  }, [runId]);
  const saveDirectory = async (event: FormEvent) => {
    event.preventDefault();
    setBusy(true); setError(''); setLastRun(null);
    try {
      await save({ ...settings, directory, include_subdirectories: subdirectories });
    } catch (problem) {
      setError(cleanupError(problem, 'Không kiểm tra hoặc lưu được đường dẫn.'));
    } finally { setBusy(false); }
  };
  const run = async () => {
    setBusy(true); setError(''); setLastRun(null);
    try {
      const { id } = await cleanupService.run('external');
      setLastRun({ id, status: 'pending', summary: null, finished_at: null });
      setRefresh((value) => value + 1);
    } catch (problem) {
      setError(cleanupError(problem, 'Không tạo được lượt xóa.'));
    } finally { setBusy(false); }
  };

  return <section className={styles.section} aria-labelledby="cleanup-external">
    <h2 id="cleanup-external">Thư mục bên ngoài</h2>
    <form className={styles.toolbar} onSubmit={(event) => void saveDirectory(event)}>
      <label className={styles.search}>Đường dẫn trên máy HCC<input value={directory}
        placeholder={'D:\\ThuMucMayQuet'} onChange={(event) => setDirectory(event.target.value)} /></label>
      <label><input type="checkbox" checked={subdirectories} onChange={(event) => setSubdirectories(event.target.checked)} /> Gồm thư mục con</label>
      <button type="submit" disabled={busy || !directory.trim()}>Kiểm tra và lưu</button>
    </form>
    {error && <p className={styles.error} role="alert">{error}</p>}
    {settings.directory && <div className={styles.warning}>
      <div>Mọi tệp trong <strong>{settings.directory}</strong> sẽ bị xóa vĩnh viễn theo lịch.</div>
      {/(?:^|\\)onedrive(?: - [^\\]+)?(?:\\|$)/i.test(settings.directory) && <div>Bản trên cloud OneDrive cũng có thể bị xóa.</div>}
    </div>}
    {settings.directory && <p>{agent?.validation === 'valid' ? `Hợp lệ, có ${agent.file_count ?? 0} tệp`
      : agent?.validation === 'invalid' ? `Không dùng được: ${agent.reason ?? 'App không truy cập được đường dẫn.'}`
      : 'Đang chờ app kiểm tra'}</p>}
    <p>{agent?.online ? 'App đang kết nối' : agent ? `Lần cuối kết nối: ${timeLabel(agent.last_seen)}` : 'App chưa kết nối'}</p>
    {settings.directory && <Schedule key={settings.version} settings={settings} save={save} />}
    <button type="button" className={styles.danger} disabled={busy || !settings.directory} onClick={() => void run()}>Xóa ngay</button>
    {lastRun && <p role="status" className={lastRun.status === 'failed' ? styles.error : styles.success}>
      {externalNotice(lastRun, agent?.online ?? false)}</p>}
    <RunLogs block="external" refresh={refresh} />
  </section>;
}

function ChatHistory({ settings, save }: { settings: CleanupSettings; save: (settings: CleanupSettings) => Promise<void> }) {
  const [counts, setCounts] = useState<{ sessions: number; queries: number } | null>(null);
  const [error, setError] = useState('');
  const [status, setStatus] = useState('');
  const [busy, setBusy] = useState(false);
  const [refresh, setRefresh] = useState(0);
  useEffect(() => {
    let active = true;
    cleanupService.chat().then((result) => { if (active) setCounts(result); }).catch((problem: unknown) => {
      if (active) setError(cleanupError(problem, 'Không tải được số phiên và câu hỏi.'));
    });
    return () => { active = false; };
  }, [refresh]);

  const clear = async () => {
    setBusy(true); setStatus(''); setError('');
    try {
      const { id } = await cleanupService.run('chat');
      const run = await cleanupService.wait(id);
      if (run.status === 'done') setStatus(`Đã xóa ${run.summary?.sessions ?? 0} phiên và ${run.summary?.queries ?? 0} câu hỏi.`);
      else if (run.status === 'running') setStatus('Lượt dọn vẫn đang chạy.');
      else setError('Lượt dọn có lỗi. Xem nhật ký.');
    } catch (problem) {
      setError(cleanupError(problem, 'Không dọn được lịch sử chat.'));
    } finally {
      setBusy(false); setRefresh((value) => value + 1);
    }
  };
  return <details className={styles.section}>
    <summary>Tùy chọn thêm</summary>
    <h2>Lịch sử chat</h2>
    {counts && <p>{counts.sessions} phiên · {counts.queries} câu hỏi</p>}
    <p>Thống kê lượt hỏi ở Tổng quan sẽ giảm theo.</p>
    <Schedule key={settings.version} settings={settings} save={save} />
    <button type="button" className={styles.danger} disabled={busy} onClick={() => void clear()}>Xóa ngay</button>
    {error && <p className={styles.error} role="alert">{error}</p>}
    {status && <p className={styles.success} role="status">{status}</p>}
    <RunLogs block="chat" refresh={refresh} />
  </details>;
}

export default function CleanupPage() {
  const [data, setData] = useState<Awaited<ReturnType<typeof cleanupService.settings>> | null>(null);
  const [error, setError] = useState('');
  useEffect(() => {
    const controller = new AbortController();
    const refresh = () => void cleanupService.settings(controller.signal).then((result) => {
      setData(result); setError('');
    }).catch((problem: unknown) => {
      if (!controller.signal.aborted) setError(cleanupError(problem, 'Không tải được cấu hình dọn dữ liệu.'));
    });
    refresh();
    const timer = window.setInterval(refresh, 5000);
    return () => { window.clearInterval(timer); controller.abort(); };
  }, []);

  const save = async (settings: CleanupSettings) => {
    const result = await cleanupService.save(settings);
    setData((previous) => previous && ({ ...previous, settings: { ...previous.settings, [settings.block]: result.settings },
      agent: settings.block === 'external' && previous.agent ? { ...previous.agent, validation: null } : previous.agent }));
  };
  let content: ReactNode = <p role="status">Đang tải cấu hình…</p>;
  if (data) content = <>
    <Forms settings={data.settings.forms} save={save} />
    <External key={data.settings.external.version} settings={data.settings.external} agent={data.agent} save={save} />
    <ChatHistory settings={data.settings.chat} save={save} />
  </>;
  return <div className={styles.page}>
    <h1>Dọn dữ liệu</h1>
    {error && <p className={styles.error} role="alert">{error}</p>}
    {(!error || data) && content}
  </div>;
}
