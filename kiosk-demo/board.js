import { makeFrames } from './config.js';
import { getVideo, videoSource } from './videos.js';

const svgNS = 'http://www.w3.org/2000/svg';
const matrices = new Map();

export function createQR(value) {
  if (!matrices.has(value)) {
    const code = globalThis.qrcode(0, 'M');
    globalThis.qrcode.stringToBytes = globalThis.qrcode.stringToBytesFuncs['UTF-8'];
    code.addData(value);
    code.make();
    const modules = code.getModuleCount();
    const segments = [];
    for (let row = 0; row < modules; row++) {
      for (let col = 0; col < modules; col++) {
        if (code.isDark(row, col)) segments.push(`M${col + 4} ${row + 4}h1v1h-1z`);
      }
    }
    // Four blank modules on all four sides, included in the white background.
    if (matrices.size >= 100) matrices.clear();
    matrices.set(value, { size: modules + 8, path: segments.join('') });
  }
  const { size, path } = matrices.get(value);
  const svg = document.createElementNS(svgNS, 'svg');
  svg.setAttribute('viewBox', `0 0 ${size} ${size}`);
  svg.setAttribute('shape-rendering', 'crispEdges');
  svg.setAttribute('role', 'img');
  svg.setAttribute('aria-label', 'Mã QR');
  const white = document.createElementNS(svgNS, 'rect');
  white.setAttribute('width', size);
  white.setAttribute('height', size);
  white.setAttribute('fill', '#fff');
  const black = document.createElementNS(svgNS, 'path');
  black.setAttribute('d', path);
  black.setAttribute('fill', '#000');
  svg.append(white, black);
  svg.dataset.modules = size;
  return svg;
}

export class IdleScreen {
  constructor(element, onExit, preview = false) {
    this.element = element;
    this.onExit = onExit;
    this.preview = preview;
    this.serial = 0;
    this.element.innerHTML = `
      <header class="board-header">
        <img src="${new URL('./portal/assets/logo-hcc.jpg', import.meta.url)}" alt="Logo Trung tâm HCC">
        <div class="board-brand"><span>Trung tâm Phục vụ hành chính công</span><strong>Xã Long Phú</strong></div>
      </header>
      <div class="slide-content">
        <section class="qr-frame" hidden>
          <div class="board-top"><div><h1 class="board-group">Bảng niêm yết thủ tục hành chính</h1><p class="board-scan-tip">Quét mã QR bằng điện thoại để xem hướng dẫn và nộp hồ sơ</p></div><div class="board-summary"><strong class="board-category"></strong><span class="board-count"></span></div></div>
          <div class="qr-board"></div>
        </section>
        <section class="video-frame" hidden>
          <div class="board-top"><div><h1>Video hướng dẫn</h1><p class="board-scan-tip video-name"></p></div><span class="video-muted">Đang tắt tiếng</span></div>
          <div class="video-stage"><p class="video-loading">Đang tải video…</p></div>
        </section>
        <section class="feature-frame" hidden>
          <div class="feature-text"><span class="feature-tab-label"></span><h1></h1><p class="feature-description"></p><ul class="feature-points"></ul><p class="feature-tab"></p></div>
          <div class="feature-visual"><img alt=""></div>
        </section>
        <div class="board-empty empty-frame" hidden>Chưa có slide nào được bật.</div>
      </div>
      <footer class="board-footer"><span class="board-wake">${preview ? 'Chạm hoặc nhấn phím để đóng xem trước' : 'Chạm vào màn hình để bắt đầu sử dụng'}</span><div class="board-dots" aria-label="Slide hiện tại"></div><div class="slide-clock" hidden><span class="slide-clock-text"></span><div class="slide-clock-track" aria-hidden="true"><span class="slide-clock-fill"></span></div></div></footer>`;
    this.content = element.querySelector('.slide-content');
    this.grid = element.querySelector('.qr-board');
    this.qrFrame = element.querySelector('.qr-frame');
    this.videoFrame = element.querySelector('.video-frame');
    this.featureFrame = element.querySelector('.feature-frame');
    this.emptyFrame = element.querySelector('.empty-frame');
    this.clock = element.querySelector('.slide-clock');
    this.clockText = element.querySelector('.slide-clock-text');
    this.clockFill = element.querySelector('.slide-clock-fill');
    this.dots = element.querySelector('.board-dots');
    this.resize = new ResizeObserver(() => this.fit());
    this.resize.observe(this.grid);
    document.fonts.ready.then(() => this.fit());
    const consume = event => { event.preventDefault(); event.stopImmediatePropagation(); };
    this.element.addEventListener('pointerdown', consume);
    this.element.addEventListener('pointerup', event => {
      consume(event);
      // Keep the overlay through the generated click, including a touch tap.
      clearTimeout(this.wakeTimer);
      this.wakeTimer = setTimeout(() => this.exit(), 350);
    });
    this.element.addEventListener('pointercancel', event => { consume(event); this.exit(); });
    this.element.addEventListener('click', event => { consume(event); this.exit(); });
    this.element.addEventListener('contextmenu', event => { consume(event); this.exit(); });
    this.element.addEventListener('wheel', event => { consume(event); this.exit(); }, { passive: false });
    document.addEventListener('keydown', event => {
      if (!this.element.hidden) { consume(event); this.exit(); }
    }, true);
  }

  show(config) {
    this.stopFrame();
    this.frames = makeFrames(config);
    this.index = 0;
    this.element.hidden = false;
    this.element.focus({ preventScroll: true });
    this.render();
  }

  hide() {
    this.stopFrame();
    clearTimeout(this.wakeTimer);
    this.element.hidden = true;
  }

  exit() {
    if (this.element.hidden) return;
    this.hide();
    this.onExit();
  }

  stopFrame() {
    this.serial++;
    clearTimeout(this.timer);
    clearInterval(this.watchdog);
    cancelAnimationFrame(this.animation);
    this.videoEvents?.abort();
    if (this.video) {
      this.video.pause();
      this.video.removeAttribute('src');
      this.video.load();
      this.video.remove();
      this.video = null;
    }
    this.revokeVideo?.();
    this.revokeVideo = null;
  }

  advance() {
    if (this.element.hidden || this.frames.length < 2) return;
    this.index = (this.index + 1) % this.frames.length;
    this.render();
  }

  render() {
    this.stopFrame();
    const frame = this.frames[this.index];
    this.qrFrame.hidden = frame?.kind !== 'qr';
    this.videoFrame.hidden = frame?.kind !== 'video';
    this.featureFrame.hidden = frame?.kind !== 'feature';
    this.emptyFrame.hidden = Boolean(frame);
    this.emptyFrame.textContent = 'Chưa có slide nào có thể hiển thị.';
    this.element.dataset.slide = frame?.id ?? '';
    this.element.dataset.frame = frame?.key ?? '';
    this.clock.hidden = this.frames.length <= 1;
    this.clockText.textContent = '';
    this.clockFill.style.transform = 'scaleX(0)';
    this.renderDots();
    if (!frame) return;

    if (frame.kind === 'qr') this.renderQR(frame);
    if (frame.kind === 'feature') this.renderFeature(frame);
    this.content.getAnimations().forEach(animation => animation.cancel());
    if (!matchMedia('(prefers-reduced-motion: reduce)').matches) this.content.animate([{ opacity: .4 }, { opacity: 1 }], { duration: 300, easing: 'ease-out' });
    if (frame.kind === 'video') this.renderVideo(frame, this.serial);
    else if (this.frames.length > 1) this.startClock(frame.seconds);
  }

  renderQR(frame) {
    const page = frame.page;
    this.element.querySelector('.board-category').textContent = frame.layout === 'groups' ? page.name : '';
    this.element.querySelector('.board-count').textContent = `${page.items.length} thủ tục`;
    this.grid.replaceChildren();
    for (const item of page.items) {
      const card = document.createElement('article');
      card.className = 'qr-card';
      card.dataset.id = item.id;
      const qr = createQR(item.url);
      const title = document.createElement('h2');
      const text = document.createElement('span');
      text.textContent = item.name;
      title.append(text);
      card.append(qr, title);
      this.grid.append(card);
    }
    if (!page.items.length) {
      const empty = document.createElement('p');
      empty.className = 'board-empty';
      empty.textContent = 'Chưa có thủ tục được niêm yết.';
      this.grid.append(empty);
    }
    this.fit();
  }

  renderDots() {
    this.dots.replaceChildren(...this.frames.map((frame, index) => {
      const dot = document.createElement('span');
      dot.className = index === this.index ? 'current' : '';
      const page = frame.kind === 'qr' && frame.pageCount > 1 ? `, trang ${frame.pageIndex + 1}/${frame.pageCount}` : '';
      dot.setAttribute('aria-label', `${frame.title}${page}${index === this.index ? ', đang hiển thị' : ''}`);
      return dot;
    }));
    this.dots.hidden = this.frames.length <= 1;
  }

  updateClock(duration, elapsed) {
    if (this.clock.hidden) return;
    const frame = this.frames[this.index];
    const next = this.frames[(this.index + 1) % this.frames.length];
    const name = next.id === frame.id && frame.kind === 'qr' ? 'Trang tiếp theo' : next.title;
    const label = Number.isFinite(duration) && duration > 0
      ? `Tiếp theo: ${name} · ${Math.max(0, Math.ceil(duration - elapsed))} giây`
      : `Tiếp theo: ${name} · Đang tải…`;
    if (this.clockText.textContent !== label) this.clockText.textContent = label;
    this.clockFill.style.transform = `scaleX(${duration > 0 ? Math.min(1, elapsed / duration) : 0})`;
  }

  startClock(seconds) {
    const start = performance.now();
    const tick = () => {
      this.updateClock(seconds, (performance.now() - start) / 1000);
      this.animation = requestAnimationFrame(tick);
    };
    tick();
    this.timer = setTimeout(() => this.advance(), seconds * 1000);
  }

  renderFeature(frame) {
    this.featureFrame.querySelector('h1').textContent = frame.title;
    this.featureFrame.querySelector('.feature-tab-label').textContent = 'Tiện ích tại kiosk';
    this.featureFrame.querySelector('.feature-description').textContent = frame.description;
    this.featureFrame.querySelector('.feature-points').replaceChildren(...frame.points.map(point => {
      const li = document.createElement('li');
      li.textContent = point;
      return li;
    }));
    this.featureFrame.querySelector('.feature-tab').textContent = `Có ở tab ${frame.tabName} trên màn hình chính`;
    const image = this.featureFrame.querySelector('img');
    image.src = new URL(`./assets/demo/${frame.image}`, import.meta.url).href;
    image.alt = frame.imageAlt;
  }

  async renderVideo(frame, serial) {
    this.videoFrame.querySelector('.video-name').textContent = '';
    const loading = this.videoFrame.querySelector('.video-loading');
    loading.hidden = false;
    this.updateClock(0, 0);
    const active = () => this.serial === serial && !this.element.hidden;
    const skip = () => {
      if (!active()) return;
      this.frames.splice(this.index, 1);
      this.index = this.frames.length ? this.index % this.frames.length : 0;
      this.render();
    };
    // A slow or unavailable IndexedDB lookup must not stall the rotation.
    this.timer = setTimeout(skip, 8000);
    try {
      const source = await getVideo(frame.videoId);
      if (!active()) return;
      if (!source) { skip(); return; }
      const { url, revoke } = videoSource(source);
      this.revokeVideo = revoke;
      this.videoFrame.querySelector('.video-name').textContent = source.name;
      const video = document.createElement('video');
      video.muted = video.defaultMuted = true;
      video.autoplay = true;
      video.playsInline = true;
      video.preload = 'auto';
      video.loop = this.frames.length === 1;
      this.video = video;
      this.videoEvents = new AbortController();
      const options = { signal: this.videoEvents.signal };
      video.addEventListener('playing', () => { clearTimeout(this.timer); loading.hidden = true; }, options);
      video.addEventListener('ended', () => this.advance(), options);
      video.addEventListener('error', skip, options);
      this.videoFrame.querySelector('.video-stage').append(video);
      video.src = url;
      const limit = frame.mode === 'limit' ? frame.limitSeconds : Infinity;
      const duration = () => Math.min(limit, Number.isFinite(video.duration) && video.duration > 0 ? video.duration : source.duration || Infinity);
      let lastTime = 0;
      let lastProgress = performance.now();
      const tick = () => {
        if (!active()) return;
        this.updateClock(duration(), video.currentTime);
        if (this.frames.length > 1 && video.currentTime >= limit) { this.advance(); return; }
        this.animation = requestAnimationFrame(tick);
      };
      this.watchdog = setInterval(() => {
        if (!active()) return;
        if (Math.abs(video.currentTime - lastTime) > .01) { lastTime = video.currentTime; lastProgress = performance.now(); }
        else if (performance.now() - lastProgress > 8000) skip();
      }, 1000);
      tick();
      await video.play().catch(skip);
    } catch { skip(); }
  }

  fit() {
    if (this.element.hidden || this.qrFrame.hidden) return;
    const cards = [...this.grid.querySelectorAll('.qr-card')];
    if (!cards.length) return;
    const { clientWidth: width, clientHeight: height } = this.grid;
    if (!width || !height) return;
    const gap = Math.max(6, Math.min(16, Math.floor(width / 100)));
    const defaultGrid = this.frames[this.index].layout === 'single' && cards.length === 18;
    const fixedColumns = defaultGrid ? (width >= height ? 6 : 3) : 0;
    let best = { size: -Infinity };
    for (let cols = fixedColumns || 1; cols <= (fixedColumns || cards.length); cols++) {
      const rows = Math.ceil(cards.length / cols);
      const cellW = Math.floor((width - (cols - 1) * gap) / cols);
      const cellH = Math.floor((height - (rows - 1) * gap) / rows);
      const pad = Math.max(2, Math.min(8, Math.floor(Math.min(cellW, cellH) / 30)));
      const font = Math.max(10, Math.min(22, Math.floor(Math.min(cellW, cellH) / 11)));
      const label = Math.ceil(font * 2.4) + 2;
      const size = Math.floor(Math.min(cellW - pad * 2, cellH - label - pad * 2));
      if (size > best.size) best = { cols, rows, cellW, cellH, size, pad, font, label };
    }
    const qrSize = Math.max(1, best.size - 2);
    // Leave 2px of slack so fractional layout sizes cannot wrap a full row early.
    const cardWidth = defaultGrid ? best.cellW - 2 : Math.min(best.cellW - 2, qrSize + best.pad * 2 + 34);
    const cardHeight = Math.min(best.cellH, qrSize + best.label + best.pad * 2 + 2);
    // Bound row width so flex wrapping preserves the chosen number of columns.
    this.grid.style.setProperty('--row-width', `${best.cols * cardWidth + (best.cols - 1) * gap + 1}px`);
    this.grid.style.setProperty('--gap', `${gap}px`);
    this.grid.style.setProperty('--card-width', `${cardWidth}px`);
    this.grid.style.setProperty('--card-height', `${cardHeight}px`);
    this.grid.style.setProperty('--card-pad', `${best.pad}px`);
    this.grid.style.setProperty('--qr-font', `${best.font}px`);
    this.grid.style.setProperty('--label-height', `${best.label}px`);
    for (const card of cards) {
      const svg = card.querySelector('svg');
      const modules = Number(svg.dataset.modules);
      const pixels = Math.floor(qrSize / modules) * modules || qrSize;
      svg.style.width = svg.style.height = `${pixels}px`;
      // Use the largest font that fits the full title within two lines.
      const title = card.querySelector('h2');
      const label = title.querySelector('span');
      let font = best.font;
      title.style.fontSize = `${font}px`;
      while (font > 1 && label.getBoundingClientRect().height > font * 2.4 + .5) {
        font--;
        title.style.fontSize = `${font}px`;
      }
    }
  }
}
