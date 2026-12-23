import { useEffect, useRef, useState } from 'react';
import {
  idleError, idleScreenService, MAX_VIDEO_BYTES, type IdleConfig, type IdleVideo, type Slide,
} from '@/services/idleScreenService';
import { PROCEDURES, procedureUrl } from '@/pages/IdleScreen/slides';

interface Options {
  savedMessage: string;
  /** Last change to the draft before it is sent. */
  prepare?: (config: IdleConfig) => IdleConfig;
}

/** Draft, videos and messages behind the idle screen settings. */
export function useIdleSettings({ savedMessage, prepare }: Options) {
  const [version, setVersion] = useState(0);
  const latestConfig = useRef<IdleConfig | null>(null);
  const [config, setConfig] = useState<IdleConfig | null>(null);
  const [videos, setVideos] = useState<IdleVideo[]>([]);
  const [dirty, setDirty] = useState(false);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<{ text: string; error?: boolean } | null>(null);
  const [upload, setUpload] = useState<{ file: File | null; name: string; progress: number | null }>({ file: null, name: '', progress: null });

  const load = async (signal?: AbortSignal) => {
    try {
      const [state, items] = await Promise.all([idleScreenService.config(signal), idleScreenService.videos(signal)]);
      setVersion(state.version);
      latestConfig.current = state.config;
      setConfig(state.config);
      setVideos(items);
      setDirty(false);
    } catch (error) {
      if (!signal?.aborted) setMessage({ text: idleError(error, 'Không tải được cấu hình màn chờ.'), error: true });
    }
  };

  useEffect(() => {
    const controller = new AbortController();
    void load(controller.signal);
    return () => controller.abort();
  }, []);

  useEffect(() => {
    if (!dirty) return;
    const warn = (event: BeforeUnloadEvent) => event.preventDefault();
    window.addEventListener('beforeunload', warn);
    return () => window.removeEventListener('beforeunload', warn);
  }, [dirty]);

  const change = (next: Partial<IdleConfig>) => {
    if (!config) return;
    const draft = { ...config, ...next };
    latestConfig.current = draft;
    setConfig(draft);
    setDirty(true);
    setMessage(null);
  };
  const changeSlide = (index: number, next: Partial<Slide>) =>
    change({ slides: config?.slides.map((s, i) => (i === index ? { ...s, ...next } as Slide : s)) });
  const move = (index: number, step: number) => {
    const slides = [...config?.slides ?? []];
    const target = index + step;
    if (target < 0 || target >= slides.length) return;
    [slides[index], slides[target]] = [slides[target]!, slides[index]!];
    change({ slides });
  };

  const procedures = config?.procedures ?? PROCEDURES;
  const invalidProcedures = procedures.some((item) => !item.name.trim() || !procedureUrl(item.url));
  /** The saved settings, or null when nothing was saved. */
  const save = async () => {
    if (!config || invalidProcedures) return null;
    setBusy(true);
    try {
      const state = await idleScreenService.save(version, prepare ? prepare(config) : config);
      setVersion(state.version);
      if (latestConfig.current === config) {
        latestConfig.current = state.config;
        setConfig(state.config);
        setDirty(false);
      }
      setMessage({ text: savedMessage });
      return state.config;
    } catch (error) {
      setMessage({ text: idleError(error, 'Chưa lưu được. Thử lại.'), error: true });
      return null;
    } finally {
      setBusy(false);
    }
  };

  const sendVideo = async () => {
    if (!upload.file) return;
    if (upload.file.size > MAX_VIDEO_BYTES) { setMessage({ text: 'Video lớn hơn 100 MB.', error: true }); return; }
    setUpload({ ...upload, progress: 0 });
    try {
      const video = await idleScreenService.upload(upload.file, upload.name, (progress) => setUpload((u) => ({ ...u, progress })));
      setVideos((current) => [video, ...current]);
      setUpload({ file: null, name: '', progress: null });
      setMessage({ text: `Đã tải lên "${video.name}". Video đã có trong tab Video hướng dẫn.` });
    } catch (error) {
      setUpload((u) => ({ ...u, progress: null }));
      setMessage({ text: idleError(error, 'Chưa tải lên được video.'), error: true });
    }
  };

  const removeVideo = async (video: IdleVideo) => {
    if (!window.confirm(`Xóa video "${video.name}"?`)) return;
    try {
      await idleScreenService.remove(video.id);
      setVideos((current) => current.filter((v) => v.id !== video.id));
    } catch (error) {
      setMessage({ text: idleError(error, 'Chưa xóa được video.'), error: true });
    }
  };

  const renameVideo = async (id: string, name: string) => {
    try {
      const item = await idleScreenService.rename(id, name);
      setVideos((current) => current.map((video) => video.id === id ? item : video));
      setMessage({ text: 'Đã đổi tên video.' });
    } catch (error) {
      setMessage({ text: idleError(error, 'Chưa đổi được tên video.'), error: true });
    }
  };

  return {
    version, config, videos, dirty, busy, message, upload, procedures, invalidProcedures,
    setMessage, setUpload, change, changeSlide, move, save, sendVideo, removeVideo, renameVideo,
  };
}

export type IdleSettings = ReturnType<typeof useIdleSettings>;
