import { useCallback, useEffect, useRef, useState } from 'react';
import { ArrowLeft, BookOpen, FileSearch, Home, Landmark, MessageSquareText, RotateCw } from 'lucide-react';
import { IdleScreen } from './IdleScreen';
import { formatDuration, isDemoConfigKey, loadConfig, PORTAL_PATH } from './idleConfig';
import styles from './KioskDemoPage.module.css';

// Simulates the Windows app (C# WinForms + WebView2): its native tab row, toolbar and the
// idle logic the real app would own. Only for looking at the idle screen in a browser.

const TABS = [
  { name: 'Văn bản thường gặp', icon: BookOpen, src: PORTAL_PATH },
  { name: 'Cổng Dịch vụ công', icon: Landmark, src: '', site: 'dichvucong.gov.vn' },
  { name: 'Chat AI', icon: MessageSquareText, src: '/chat?desktop=1' },
  { name: 'Tra cứu hồ sơ', icon: FileSearch, src: '', site: 'dichvucong.gov.vn/tra-cuu-ho-so' },
] as const;

const ACTIVITY = ['pointerdown', 'pointermove', 'keydown', 'wheel', 'touchstart'] as const;

type Phase = 'using' | 'asking' | 'idle' | 'leaving';

/** What the real app does through WebView2 (clear cookies, storage, cache of all 4 profiles). */
function wipeSession() {
  try { sessionStorage.clear(); } catch { /* ignore */ }
  try {
    for (const key of Object.keys(localStorage)) if (!isDemoConfigKey(key)) localStorage.removeItem(key);
  } catch { /* ignore */ }
}

interface KioskProps {
  /** Standalone HTML build: screenshots of the real pages instead of live iframes. */
  tabImages?: Partial<Record<number, string>>;
  previewImages?: Record<string, string>;
  onOpenAdmin?: () => void;
  /** Demo-only strip (countdown, "go idle now", admin link). Off in the review file. */
  demoControls?: boolean;
}

export default function KioskDemoPage({ tabImages, previewImages, onOpenAdmin, demoControls = true }: KioskProps = {}) {
  const [config, setConfig] = useState(loadConfig);
  const [tab, setTab] = useState(0);
  const [opened, setOpened] = useState<boolean[]>([true, false, false, false]);
  const [session, setSession] = useState(0);
  // Opens as if the previous person just walked away: countdown first, then the idle screen.
  const [phase, setPhase] = useState<Phase>('asking');
  const [now, setNow] = useState(() => Date.now());
  const lastActivity = useRef(Date.now());
  const askStarted = useRef(Date.now());

  // Admin edits in another tab show up here without a reload.
  useEffect(() => {
    const onStorage = () => setConfig(loadConfig());
    window.addEventListener('storage', onStorage);
    return () => window.removeEventListener('storage', onStorage);
  }, []);

  const markActive = useCallback(() => { lastActivity.current = Date.now(); }, []);

  useEffect(() => {
    ACTIVITY.forEach((type) => window.addEventListener(type, markActive, { passive: true }));
    return () => ACTIVITY.forEach((type) => window.removeEventListener(type, markActive));
  }, [markActive]);

  // Taps inside the pages count too (the real app reads them from Windows for every tab).
  const watchFrame = (frame: HTMLIFrameElement | null) => {
    try {
      const win = frame?.contentWindow;
      if (!win) return;
      ACTIVITY.forEach((type) => win.addEventListener(type, markActive, { passive: true }));
    } catch { /* cross-origin page: the real app still sees it, this demo cannot */ }
  };

  const goIdle = useCallback(() => {
    wipeSession();
    setSession((s) => s + 1);
    setOpened([true, false, false, false]);
    setTab(0);
    setPhase('idle');
  }, []);

  useEffect(() => {
    const timer = window.setInterval(() => {
      const t = Date.now();
      setNow(t);
      if (!config.enabled) return;
      if (phase === 'using' && t - lastActivity.current >= config.idleSeconds * 1000) {
        askStarted.current = t;
        setPhase('asking');
      } else if (phase === 'asking' && t - askStarted.current >= config.askSeconds * 1000) {
        goIdle();
      }
    }, 500);
    return () => window.clearInterval(timer);
  }, [config, phase, goIdle]);

  const keepUsing = () => { markActive(); setPhase('using'); };
  // The idle layer fades out and keeps catching the same tap, so it never lands on a button below.
  const exitIdle = () => {
    markActive();
    setPhase('leaving');
    window.setTimeout(() => setPhase((p) => (p === 'leaving' ? 'using' : p)), 350);
  };

  const selectTab = (i: number) => {
    setTab(i);
    setOpened((o) => o.map((v, j) => v || j === i));
  };

  const untilAsk = Math.max(0, Math.ceil((config.idleSeconds * 1000 - (now - lastActivity.current)) / 1000));
  const askLeft = Math.max(0, Math.ceil((config.askSeconds * 1000 - (now - askStarted.current)) / 1000));

  return (
    <div className={styles.app}>
      <div className={styles.tabRow} role="tablist" aria-label="Chức năng">
        {TABS.map((t, i) => {
          const Icon = t.icon;
          return (
            <button key={t.name} type="button" role="tab" aria-selected={tab === i}
              className={tab === i ? styles.tabActive : styles.tab} onClick={() => selectTab(i)}>
              <Icon size={24} aria-hidden="true" />{t.name}
            </button>
          );
        })}
      </div>
      <div className={styles.toolbar}>
        <button type="button" className={styles.tool}><ArrowLeft size={16} aria-hidden="true" />Quay lại</button>
        <button type="button" className={styles.tool}><Home size={16} aria-hidden="true" />Trang đầu</button>
        <button type="button" className={styles.tool}><RotateCw size={16} aria-hidden="true" />Tải lại</button>
        {demoControls && (
          <div className={styles.demoBar}>
            <span>Demo · {config.enabled ? `không chạm thêm ${formatDuration(untilAsk)} sẽ hỏi "còn dùng không"` : 'màn chờ đang tắt'}</span>
            <button type="button" className={styles.demoButton} onClick={goIdle}>Vào màn chờ ngay</button>
            {onOpenAdmin
              ? <button type="button" className={styles.demoLinkButton} onClick={onOpenAdmin}>Cấu hình màn chờ</button>
              : <a className={styles.demoLink} href="/demo/admin-man-cho" target="_blank" rel="noreferrer">Cấu hình màn chờ</a>}
          </div>
        )}
      </div>
      <div className={styles.content}>
        {TABS.map((t, i) => opened[i] && (
          <div key={`${t.name}-${session}`} className={styles.pane} hidden={tab !== i}>
            {tabImages?.[i] ? (
              <div className={styles.shot}><img src={tabImages[i]} alt={`Ảnh chụp trang ${t.name}`} /></div>
            ) : t.src && !tabImages ? (
              <iframe className={styles.frame} src={t.src} title={t.name}
                onLoad={(e) => watchFrame(e.currentTarget)} />
            ) : (
              <div className={styles.external}>
                <t.icon size={56} aria-hidden="true" />
                <h2>{t.name}</h2>
                <p>{'site' in t ? t.site : ''}</p>
              </div>
            )}
          </div>
        ))}
      </div>

      {phase === 'asking' && (
        <div className={styles.backdrop}>
          <div role="dialog" aria-modal="true" aria-labelledby="ask-title" className={styles.dialog}>
            <div className={styles.ring}
              style={{ background: `conic-gradient(#b01d34 ${(askLeft / config.askSeconds) * 360}deg, #faedf0 0)` }}>
              <span>{askLeft}</span>
            </div>
            <h2 id="ask-title">Bạn còn đang sử dụng?</h2>
            <p>Nếu không chạm, sau {askLeft} giây máy sẽ xóa thông tin bạn đã nhập để bảo vệ dữ liệu cá nhân.</p>
            <button type="button" className={styles.primary} onClick={keepUsing} autoFocus>Tiếp tục sử dụng</button>
            <button type="button" className={styles.secondary} onClick={goIdle}>Kết thúc và xóa thông tin</button>
          </div>
        </div>
      )}

      {(phase === 'idle' || phase === 'leaving') && (
        <div className={phase === 'leaving' ? styles.idleLeaving : styles.idleLayer}>
          <IdleScreen config={config} onExit={exitIdle} previewImages={previewImages} />
        </div>
      )}
    </div>
  );
}
