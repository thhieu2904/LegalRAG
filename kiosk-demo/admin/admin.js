import { GROUPS, STORAGE_KEY, isHttps, isOfficial, loadDefaults, readConfig, slideDefinition, validConfig } from '../config.js';
import { createQR, IdleScreen } from '../board.js';
import { listVideos, uploadVideo, deleteVideo, renameVideo, restoreSample, formatDuration, formatSize } from '../videos.js';

const $ = selector => document.querySelector(selector);
const defaults = await loadDefaults();
let draft = readConfig(defaults);
let videos = await listVideos();
const form = $('#settings-form');
const adminShell = $('#admin-shell');
const previewElement = $('#preview-board');
const fields = { idleMinutes: $('#idle-minutes'), countdownSeconds: $('#countdown-seconds'), layout: $('#layout'), pageSeconds: $('#page-seconds') };

function showPage() {
  const links = [...document.querySelectorAll('[data-page]')];
  const name = links.some(link => link.dataset.page === location.hash.slice(1)) ? location.hash.slice(1) : 'man-cho';
  for (const link of links) {
    const active = link.dataset.page === name;
    link.classList.toggle('active', active);
    if (active) link.setAttribute('aria-current', 'page'); else link.removeAttribute('aria-current');
    $(`#${link.dataset.page}`).hidden = !active;
  }
}

function notice(text, kind = '') {
  const el = $('#notice');
  el.textContent = text;
  el.className = kind;
}

function dirty() { notice('Có thay đổi chưa lưu.'); }
function count() { $('#selected-count').textContent = `Đã chọn ${draft.items.filter(item => item.selected).length}/${draft.items.length} thủ tục`; }

function countSlides() { $('#slide-count').textContent = `Đã bật ${draft.slides.filter(slide => slide.enabled).length}/${draft.slides.length} slide`; }

function renderSlides() {
  const rows = draft.slides.map((slide, index) => {
    const definition = slideDefinition(slide.id);
    const row = document.createElement('div');
    row.className = 'slide-row';
    row.dataset.slideId = slide.id;
    row.innerHTML = '<div class="slide-check"><input type="checkbox" class="slide-enabled"></div><div class="slide-info"><span class="slide-position"></span><strong></strong></div><div class="slide-controls"></div><div class="slide-order"><button type="button" class="button move-up" aria-label="Chuyển lên">↑</button><button type="button" class="button move-down" aria-label="Chuyển xuống">↓</button></div>';
    row.querySelector('.slide-position').textContent = `${index + 1}.`;
    row.querySelector('.slide-info strong').textContent = definition.title;
    const enabled = row.querySelector('.slide-enabled');
    enabled.checked = slide.enabled;
    enabled.setAttribute('aria-label', `Hiện ${definition.title}`);
    enabled.addEventListener('change', () => { slide.enabled = enabled.checked; countSlides(); dirty(); });
    const controls = row.querySelector('.slide-controls');
    if (definition.kind === 'video') {
      controls.innerHTML = '<label>Video<select class="slide-video"></select></label><div class="video-duration-controls"><label>Chế độ<select class="video-mode"><option value="full">Chạy hết video</option><option value="limit">Giới hạn N giây</option></select></label><label class="limit-label">Giây<input type="number" class="video-limit" min="1" step="1" required></label></div>';
      const select = controls.querySelector('.slide-video');
      select.add(new Option('Chưa chọn video', ''));
      for (const video of videos) select.add(new Option(video.name, video.id));
      if (slide.videoId && !videos.some(video => video.id === slide.videoId)) select.add(new Option('Video không còn trong kho', slide.videoId));
      select.value = slide.videoId;
      select.addEventListener('change', () => { slide.videoId = select.value; dirty(); });
      const mode = controls.querySelector('.video-mode');
      const limit = controls.querySelector('.video-limit');
      mode.value = slide.mode;
      limit.value = slide.limitSeconds;
      const syncMode = () => {
        limit.disabled = mode.value !== 'limit';
        controls.querySelector('.limit-label').hidden = limit.disabled;
        if (limit.disabled && (!Number.isInteger(slide.limitSeconds) || slide.limitSeconds < 1)) {
          slide.limitSeconds = 5; limit.value = 5;
        }
      };
      mode.addEventListener('change', () => { slide.mode = mode.value; syncMode(); dirty(); });
      limit.addEventListener('input', () => { slide.limitSeconds = limit.valueAsNumber; dirty(); });
      syncMode();
    } else {
      controls.innerHTML = '<label><span></span><input type="number" class="slide-seconds" min="1" step="1" required></label>';
      controls.querySelector('span').textContent = definition.kind === 'qr' ? 'Một trang (giây)' : 'Thời gian (giây)';
      const seconds = controls.querySelector('.slide-seconds');
      seconds.value = slide.seconds;
      seconds.setAttribute('aria-label', `Thời gian ${definition.title} (giây)`);
      seconds.addEventListener('input', () => { slide.seconds = seconds.valueAsNumber; dirty(); });
      if (definition.kind === 'qr') {
        const info = document.createElement('small');
        info.className = 'muted'; info.textContent = 'Chia theo nhóm dùng thời gian mỗi trang ở trên.';
        controls.append(info);
      }
    }
    const up = row.querySelector('.move-up');
    const down = row.querySelector('.move-down');
    up.disabled = index === 0; down.disabled = index === draft.slides.length - 1;
    up.setAttribute('aria-label', `Chuyển ${definition.title} lên`);
    down.setAttribute('aria-label', `Chuyển ${definition.title} xuống`);
    const move = step => {
      [draft.slides[index], draft.slides[index + step]] = [draft.slides[index + step], draft.slides[index]];
      renderSlides(); dirty();
      $(`[data-slide-id="${slide.id}"] .${step < 0 ? 'move-up' : 'move-down'}`).focus();
    };
    up.addEventListener('click', () => move(-1)); down.addEventListener('click', () => move(1));
    return row;
  });
  $('#slides-list').replaceChildren(...rows);
  countSlides();
}

function videoNotice(text, error = false) {
  const el = $('#video-notice');
  el.textContent = text;
  el.className = error ? 'notice-error' : 'notice-success';
}

function referencesVideo(config, id) { return config.slides.some(slide => slide.videoId === id); }

async function refreshVideos() {
  videos = await listVideos();
  renderVideos();
  renderSlides();
}

function renderVideos() {
  const rows = videos.map(video => {
    const row = document.createElement('tr');
    row.dataset.videoId = video.id;
    row.innerHTML = '<td><input class="video-name-input" type="text" maxlength="180" aria-label="Tên video"></td><td class="video-length"></td><td class="video-size"></td><td><div class="video-actions"><button class="button rename-video" type="button">Lưu tên</button><button class="button outline-danger delete-video" type="button">Xóa</button></div></td>';
    const input = row.querySelector('.video-name-input');
    input.value = video.name;
    row.querySelector('.video-length').textContent = formatDuration(video.duration);
    row.querySelector('.video-size').textContent = formatSize(video.size);
    row.querySelector('.rename-video').addEventListener('click', async () => {
      try { await renameVideo(video.id, input.value); await refreshVideos(); videoNotice('Đã đổi tên video.'); }
      catch (error) { videoNotice(error.message || 'Không thể đổi tên video.', true); }
    });
    row.querySelector('.delete-video').addEventListener('click', async () => {
      if (referencesVideo(draft, video.id) || referencesVideo(readConfig(defaults), video.id)) {
        videoNotice('Video đang được slide sử dụng. Hãy gỡ video khỏi slide và lưu cấu hình trước khi xóa.', true);
        return;
      }
      try { await deleteVideo(video.id); await refreshVideos(); videoNotice('Đã xóa video.'); }
      catch { videoNotice('Không thể xóa video.', true); }
    });
    return row;
  });
  if (!rows.length) {
    const row = document.createElement('tr');
    row.innerHTML = '<td colspan="4" class="muted">Chưa có video.</td>';
    rows.push(row);
  }
  $('#videos-list').replaceChildren(...rows);
}

function renderRow(item) {
  const row = document.createElement('tr');
  row.dataset.id = item.id;
  row.innerHTML = '<td><input type="checkbox" class="selected"></td><td><div class="qr-preview"></div></td><td><input type="text" class="item-name" required maxlength="160" placeholder="Tên thủ tục"></td><td><select class="item-group"></select></td><td><input type="url" class="item-url" required placeholder="https://…"><small class="url-warning"></small></td><td class="row-actions"></td>';
  const selected = row.querySelector('.selected');
  const name = row.querySelector('.item-name');
  const group = row.querySelector('.item-group');
  const url = row.querySelector('.item-url');
  const warning = row.querySelector('.url-warning');
  const qr = row.querySelector('.qr-preview');
  selected.checked = item.selected;
  selected.setAttribute('aria-label', `Hiện ${item.name || 'thủ tục mới'}`);
  name.value = item.name;
  name.setAttribute('aria-label', 'Tên thủ tục');
  group.setAttribute('aria-label', 'Nhóm thủ tục');
  for (const entry of GROUPS) group.add(new Option(entry.name, entry.id, false, entry.id === item.group));
  url.value = item.url;
  url.setAttribute('aria-label', 'Liên kết HTTPS');

  function updateQR() {
    const value = url.value.trim();
    url.setCustomValidity('');
    warning.textContent = '';
    warning.className = 'url-warning';
    qr.replaceChildren();
    if (!isHttps(value)) {
      if (value) { url.setCustomValidity('Liên kết phải bắt đầu bằng https:// và có tên miền hợp lệ.'); warning.textContent = 'Yêu cầu liên kết HTTPS.'; warning.classList.add('invalid'); }
      qr.textContent = '—';
      return;
    }
    try { qr.append(createQR(value)); }
    catch { url.setCustomValidity('Liên kết quá dài để tạo mã QR.'); warning.textContent = 'Liên kết quá dài để tạo mã QR.'; warning.classList.add('invalid'); return; }
    if (!isOfficial(value)) { warning.textContent = 'Link ngoài dichvucong.gov.vn'; warning.classList.add('external'); }
  }

  selected.addEventListener('change', () => { item.selected = selected.checked; count(); dirty(); });
  name.addEventListener('input', () => {
    item.name = name.value.trim();
    name.setCustomValidity(item.name ? '' : 'Vui lòng nhập tên thủ tục.');
    selected.setAttribute('aria-label', `Hiện ${item.name || 'thủ tục mới'}`);
    dirty();
  });
  group.addEventListener('change', () => { item.group = group.value; dirty(); });
  url.addEventListener('input', () => { item.url = url.value.trim(); updateQR(); dirty(); });
  if (item.custom) {
    const remove = document.createElement('button');
    remove.type = 'button'; remove.className = 'button outline-danger'; remove.textContent = 'Xóa';
    remove.setAttribute('aria-label', `Xóa thủ tục tự thêm`);
    remove.addEventListener('click', () => { draft.items = draft.items.filter(entry => entry.id !== item.id); row.remove(); count(); dirty(); });
    row.querySelector('.row-actions').append(remove);
  }
  updateQR();
  return row;
}

function render() {
  for (const [key, input] of Object.entries(fields)) input.value = draft[key];
  $('#procedures').replaceChildren(...draft.items.map(renderRow));
  renderSlides();
  renderVideos();
  count();
}

function currentDraft() {
  if (!form.reportValidity()) return null;
  for (const [key, input] of Object.entries(fields)) draft[key] = input.tagName === 'SELECT' ? input.value : input.valueAsNumber;
  if (!validConfig(draft)) { notice('Vui lòng kiểm tra lại cấu hình.', 'notice-error'); return null; }
  return structuredClone(draft);
}

function persist(config, message) {
  try { localStorage.setItem(STORAGE_KEY, JSON.stringify(config)); notice(message, 'notice-success'); }
  catch { notice('Không thể lưu vào trình duyệt này.', 'notice-error'); }
}

const preview = new IdleScreen(previewElement, () => {
  adminShell.inert = false;
  if (document.fullscreenElement === previewElement) document.exitFullscreen().catch(() => {});
  $('#preview').focus();
}, true);

form.addEventListener('submit', event => {
  event.preventDefault();
  const config = currentDraft();
  if (config) persist(config, 'Đã lưu cấu hình màn chờ.');
});
Object.values(fields).forEach(input => input.addEventListener('input', dirty));
$('#video-file').addEventListener('change', async event => {
  const input = event.target;
  const file = input.files[0];
  if (!file) return;
  input.disabled = true;
  videoNotice('Đang đọc và lưu video…');
  try { await uploadVideo(file); await refreshVideos(); videoNotice('Đã lưu video trên trình duyệt này.'); }
  catch (error) { videoNotice(error.message || 'Không thể lưu video.', true); }
  finally { input.value = ''; input.disabled = false; }
});
$('#add-item').addEventListener('click', () => {
  const item = { id: `custom-${crypto.randomUUID()}`, name: '', group: GROUPS[0].id, url: '', selected: true, custom: true };
  draft.items.push(item);
  const row = renderRow(item);
  $('#procedures').append(row);
  row.querySelector('.item-name').focus();
  count(); dirty();
});
$('#restore').addEventListener('click', async () => {
  try { await restoreSample(); videos = await listVideos(); }
  catch { /* The bundled sample is available when IndexedDB is blocked. */ }
  draft = structuredClone(defaults);
  render();
  persist(draft, 'Đã khôi phục cấu hình mặc định.');
});
$('#preview').addEventListener('click', () => {
  const config = currentDraft();
  if (!config) return;
  adminShell.inert = true;
  preview.show(config);
  previewElement.requestFullscreen?.().catch(() => {});
});
document.addEventListener('fullscreenchange', () => {
  if (!document.fullscreenElement && !previewElement.hidden) preview.exit();
});
window.addEventListener('hashchange', showPage);
render();
showPage();
