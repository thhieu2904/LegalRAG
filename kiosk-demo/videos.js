const SAMPLE = {
  id: 'sample', name: 'Tra cứu thủ tục và hỏi Chat AI (video mẫu)', size: 516438,
  duration: 59.7, url: new URL('./assets/demo/huong-dan-mau.webm', import.meta.url).href, builtin: true,
};
const DB_NAME = 'hcc-kiosk-videos';
const STORE = 'videos';
export const MAX_VIDEO_BYTES = 100 * 1024 * 1024;

function openDb() {
  return new Promise((resolve, reject) => {
    const request = indexedDB.open(DB_NAME, 1);
    request.onupgradeneeded = () => request.result.createObjectStore(STORE, { keyPath: 'id' });
    request.onsuccess = () => resolve(request.result);
    request.onerror = () => reject(request.error);
  });
}

async function transaction(mode, operation) {
  const db = await openDb();
  try {
    return await new Promise((resolve, reject) => {
      const tx = db.transaction(STORE, mode);
      const request = operation(tx.objectStore(STORE));
      tx.oncomplete = () => resolve(request.result);
      tx.onabort = tx.onerror = () => reject(tx.error || request.error || new Error('Không lưu được video.'));
    });
  } finally { db.close(); }
}

export async function listVideos() {
  const stored = await transaction('readonly', store => store.getAll()).catch(() => []);
  const sample = stored.find(video => video.id === SAMPLE.id);
  return [...(sample?.deleted ? [] : [{ ...SAMPLE, name: sample?.name || SAMPLE.name }]), ...stored.filter(video => video.id !== SAMPLE.id)];
}

export async function getVideo(id) {
  const video = await transaction('readonly', store => store.get(id)).catch(() => undefined);
  if (id === SAMPLE.id) return video?.deleted ? undefined : { ...SAMPLE, name: video?.name || SAMPLE.name };
  return video;
}

export function videoSource(video) {
  if (video.url) return { url: video.url, revoke: () => {} };
  const url = URL.createObjectURL(video.blob);
  return { url, revoke: () => URL.revokeObjectURL(url) };
}

function readDuration(blob) {
  return new Promise((resolve, reject) => {
    const url = URL.createObjectURL(blob);
    const probe = document.createElement('video');
    probe.preload = 'metadata';
    const finish = (error, duration) => {
      clearTimeout(timeout);
      probe.onloadedmetadata = probe.ondurationchange = probe.onseeked = probe.onerror = null;
      probe.removeAttribute('src');
      probe.load();
      URL.revokeObjectURL(url);
      if (error) reject(error); else resolve(duration);
    };
    const failed = () => finish(new Error('Không đọc được video. Vui lòng chọn tệp MP4 hoặc WebM hợp lệ.'));
    const timeout = setTimeout(failed, 8000);
    const finiteDuration = () => Number.isFinite(probe.duration) && probe.duration > 0;
    probe.onloadedmetadata = () => {
      if (finiteDuration()) finish(null, probe.duration);
      else {
        // Some recorded WebM files omit duration metadata. Seeking to the end
        // lets Chromium discover the real duration from the locally stored data.
        probe.currentTime = 1e10;
      }
    };
    probe.ondurationchange = () => { if (finiteDuration()) finish(null, probe.duration); };
    probe.onseeked = () => { if (finiteDuration()) finish(null, probe.duration); };
    probe.onerror = failed;
    probe.src = url;
  });
}

export async function uploadVideo(file) {
  const extension = file.name.match(/\.(mp4|webm)$/i)?.[1].toLowerCase();
  if (!extension || (file.type && !['video/mp4', 'video/webm'].includes(file.type))) throw new Error('Chỉ chấp nhận video MP4 hoặc WebM.');
  if (!file.size || file.size > MAX_VIDEO_BYTES) throw new Error('Video phải có dung lượng từ 1 byte đến 100 MB.');
  const blob = file.slice(0, file.size, `video/${extension}`);
  const video = { id: `video-${crypto.randomUUID()}`, name: file.name, size: file.size, duration: await readDuration(blob), blob };
  await transaction('readwrite', store => store.put(video));
  return video;
}

export async function renameVideo(id, name) {
  const video = await getVideo(id);
  if (!video || !name.trim()) throw new Error('Vui lòng nhập tên video.');
  const record = video.builtin ? { id, name: name.trim() } : { ...video, name: name.trim() };
  await transaction('readwrite', store => store.put(record));
}

export async function deleteVideo(id) {
  if (id === SAMPLE.id) await transaction('readwrite', store => store.put({ id, deleted: true }));
  else await transaction('readwrite', store => store.delete(id));
}

export async function restoreSample() {
  await transaction('readwrite', store => store.delete(SAMPLE.id));
}

export function formatDuration(seconds) {
  const rounded = Math.round(seconds);
  return `${Math.floor(rounded / 60)}:${String(rounded % 60).padStart(2, '0')}`;
}

export function formatSize(bytes) {
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}
