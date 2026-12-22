export const STORAGE_KEY = 'hcc-kiosk-settings-v2';
export const GROUPS = [
  { id: 'civil', name: 'Hộ tịch' },
  { id: 'certification', name: 'Chứng thực' },
  { id: 'business', name: 'Kinh doanh' },
  { id: 'land', name: 'Đất đai' },
];

export const SLIDES = [
  { id: 's-qr', kind: 'qr', title: 'Bảng QR' },
  { id: 's-video', kind: 'video', title: 'Video hướng dẫn' },
  {
    id: 's-chat', kind: 'feature', title: 'Chat AI pháp luật',
    description: 'Hỏi bằng lời nói hoặc gõ chữ. AI trả lời dựa trên văn bản pháp luật và chỉ rõ nguồn trích dẫn.',
    points: ['Nói tiếng Việt, AI tự đọc câu trả lời', 'Gợi ý biểu mẫu và điền sẵn từ CCCD', 'Xem văn bản tham khảo ngay trong câu trả lời'],
    tabName: 'Chat AI', image: 'chat.jpg', imageAlt: 'Giao diện hỏi đáp pháp luật AI',
  },
  {
    id: 's-portal', kind: 'feature', title: 'Thủ tục thường gặp',
    description: 'Tìm nhanh 20 thủ tục hay làm nhất tại xã, xem giấy tờ cần chuẩn bị và cách thực hiện.',
    points: ['Tìm theo tên, có dấu hoặc không dấu', 'Chia theo nhóm Hộ tịch, Chứng thực, Kinh doanh, Đất đai', 'Mở thẳng trang thủ tục trên Cổng Dịch vụ công'],
    tabName: 'Văn bản thường gặp', image: 'portal.jpg', imageAlt: 'Danh mục và tìm kiếm thủ tục',
  },
  {
    id: 's-dvc', kind: 'feature', title: 'Nộp hồ sơ trực tuyến',
    description: 'Đăng nhập VNeID trên Cổng Dịch vụ công Quốc gia để nộp hồ sơ ngay tại kiosk.',
    points: ['Không cần xếp hàng chờ nộp giấy', 'Thông tin được xóa khi bạn rời kiosk', 'Tra cứu tiến độ ở tab Tra cứu hồ sơ'],
    tabName: 'Cổng Dịch vụ công', image: 'portal-full.jpg', imageAlt: 'Danh mục liên kết trực tiếp đến các thủ tục trên Cổng Dịch vụ công',
  },
];

export function slideDefinition(id) {
  return SLIDES.find(slide => slide.id === id);
}

export function defaultConfig(catalog) {
  return {
    idleMinutes: 2,
    countdownSeconds: 20,
    layout: 'single',
    pageSeconds: 20,
    items: [...catalog.items].sort((a, b) => a.order - b.order).map(({ id, name, group, url }, index) => ({ id, name, group, url, selected: index < 18, custom: false })),
    slides: SLIDES.map(slide => slide.kind === 'video'
      ? { id: slide.id, enabled: true, videoId: 'sample', mode: 'full', limitSeconds: 5 }
      : { id: slide.id, enabled: true, seconds: slide.kind === 'qr' ? 30 : 12 }),
  };
}

export async function loadDefaults() {
  const response = await fetch(new URL('./portal/data/catalog.json', import.meta.url));
  if (!response.ok) throw new Error('Không tải được danh mục thủ tục.');
  return defaultConfig(await response.json());
}

export function isHttps(value) {
  try { return new URL(value).protocol === 'https:' && /^https:\/\//i.test(value); }
  catch { return false; }
}

export function isOfficial(value) {
  if (!isHttps(value)) return false;
  const host = new URL(value).hostname;
  return host === 'dichvucong.gov.vn' || host.endsWith('.dichvucong.gov.vn');
}

export function validConfig(config) {
  return config && Number.isFinite(config.idleMinutes) && config.idleMinutes >= 0.5 && Number.isInteger(config.idleMinutes * 2)
    && Number.isInteger(config.countdownSeconds) && config.countdownSeconds >= 1
    && Number.isInteger(config.pageSeconds) && config.pageSeconds >= 1
    && ['groups', 'single'].includes(config.layout) && Array.isArray(config.items)
    && config.items.every(item => item && typeof item.id === 'string' && typeof item.name === 'string' && item.name.trim()
      && GROUPS.some(group => group.id === item.group) && typeof item.url === 'string' && isHttps(item.url)
      && typeof item.selected === 'boolean' && typeof item.custom === 'boolean')
    && Array.isArray(config.slides) && config.slides.length === SLIDES.length
    && new Set(config.slides.map(slide => slide?.id)).size === SLIDES.length
    && config.slides.every(slide => {
      const definition = slideDefinition(slide?.id);
      if (!definition || typeof slide.enabled !== 'boolean') return false;
      if (definition.kind === 'video') return typeof slide.videoId === 'string'
        && ['full', 'limit'].includes(slide.mode) && positiveSeconds(slide.limitSeconds);
      return positiveSeconds(slide.seconds);
    });
}

function positiveSeconds(value) { return Number.isInteger(value) && value >= 1; }

export function readConfig(defaults) {
  try {
    const config = JSON.parse(localStorage.getItem(STORAGE_KEY));
    if (validConfig(config)) return config;
  } catch { /* Start with catalog defaults if browser storage is unavailable. */ }
  return structuredClone(defaults);
}

const groupedPages = [
  { name: 'Hộ tịch', groups: ['civil'] },
  { name: 'Chứng thực', groups: ['certification'] },
  { name: 'Kinh doanh và Đất đai', groups: ['business', 'land'] },
];

export function makePages(config) {
  const selected = config.items.filter(item => item.selected);
  if (config.layout === 'single') return [{ name: 'Thủ tục hành chính', items: selected }];
  const pages = groupedPages.map(page => ({ name: page.name, items: selected.filter(item => page.groups.includes(item.group)) }))
    .filter(page => page.items.length);
  return pages.length ? pages : [{ name: 'Thủ tục hành chính', items: [] }];
}

export function makeFrames(config) {
  const frames = [];
  for (const slide of config.slides) {
    if (!slide.enabled) continue;
    const definition = slideDefinition(slide.id);
    if (definition.kind === 'qr') {
      const pages = makePages(config);
      pages.forEach((page, index) => frames.push({ ...definition, key: `${slide.id}-${index + 1}`, page,
        pageIndex: index, pageCount: pages.length, layout: config.layout,
        seconds: config.layout === 'groups' ? config.pageSeconds : slide.seconds }));
    } else if (definition.kind === 'video') {
      if (slide.videoId) frames.push({ ...definition, ...slide, key: slide.id });
    } else {
      frames.push({ ...definition, ...slide, key: slide.id });
    }
  }
  return frames;
}
