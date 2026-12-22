import { useEffect, useRef, useState } from 'react';
import { ArrowLeft, PlayCircle } from 'lucide-react';
import { idleScreenService, videoUrl, type PublicIdleVideo } from '@/services/idleScreenService';
import { usePublicIdle } from './usePublicIdle';
import styles from './IdleScreen.module.css';

export default function GuideVideosPage() {
  const { data, status, retry } = usePublicIdle(idleScreenService.publicVideos);
  const [selected, setSelected] = useState<PublicIdleVideo | null>(null);
  const [failed, setFailed] = useState(false);
  const video = useRef<HTMLVideoElement>(null);

  useEffect(() => {
    document.title = 'Video hướng dẫn · Trung tâm HCC Long Phú';
    const pauseWhenHidden = () => { if (document.hidden) video.current?.pause(); };
    document.addEventListener('visibilitychange', pauseWhenHidden);
    return () => document.removeEventListener('visibilitychange', pauseWhenHidden);
  }, []);

  return <main className={styles.guide}>
    {!selected && <h1>Video hướng dẫn</h1>}
    {selected ? <section className={styles.player}>
      <header>
        <button type="button" onClick={() => setSelected(null)}><ArrowLeft aria-hidden="true" /> Quay lại danh sách</button>
        <h1>{selected.name}</h1>
      </header>
      {failed ? <p role="alert">Không phát được video này.</p> :
        <video data-guide-video ref={video} src={videoUrl(selected.id)} aria-label={selected.name} controls autoPlay playsInline
          onPlay={(event) => { if (document.hidden) event.currentTarget.pause(); }}
          onError={() => setFailed(true)} />}
    </section> : <>
      {status === 'loading' && <p role="status">Đang tải…</p>}
      {status === 'offline' && <div role="status" className={styles.connection}>
        <p>Không kết nối được với kho video.</p><button type="button" onClick={retry}>Thử lại</button>
      </div>}
      {status === 'ready' && data?.length === 0 && <p>Chưa có video.</p>}
      <div className={styles.videoList}>
        {data?.map((item) => <button type="button" key={item.id} onClick={() => { setFailed(false); setSelected(item); }}>
          <PlayCircle size={44} aria-hidden="true" /><span>{item.name}</span>
        </button>)}
      </div>
    </>}
  </main>;
}
