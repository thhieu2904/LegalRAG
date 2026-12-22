// Idle screen slide logic and catalog copy. Transpiles the real TS; no browser or network.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const { test } = require('node:test');
const ts = require('typescript');

const src = path.resolve(__dirname, '../src');
const repo = path.resolve(__dirname, '../..');
const cache = new Map();
function loadSource(filename) {
  const resolved = ['', '.ts', '.tsx'].map((ext) => filename + ext).find((f) => fs.existsSync(f) && fs.statSync(f).isFile());
  assert(resolved, `Missing module ${filename}`);
  if (cache.has(resolved)) return cache.get(resolved).exports;
  const module = { exports: {} };
  cache.set(resolved, module);
  if (resolved.endsWith('.json')) {
    module.exports = JSON.parse(fs.readFileSync(resolved, 'utf8'));
    return module.exports;
  }
  const compiled = ts.transpileModule(fs.readFileSync(resolved, 'utf8'), {
    compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022, jsx: ts.JsxEmit.ReactJSX, esModuleInterop: true },
  }).outputText;
  const localRequire = (specifier) => {
    if (specifier === '@/services/api/client') return { ADMIN_SERVICE_URL: 'http://admin.test', apiClient: {} };
    if (specifier.endsWith('.css')) return { __esModule: true, default: {} };
    if (specifier.startsWith('@/')) return loadSource(path.join(src, specifier.slice(2)));
    if (specifier.startsWith('.')) return loadSource(path.resolve(path.dirname(resolved), specifier));
    if (specifier === 'axios') return { __esModule: true, default: { create: () => ({}), isAxiosError: () => false } };
    return require(specifier);
  };
  new vm.Script(`(function(module,exports,require){${compiled}\n})`, { filename: resolved })
    .runInThisContext()(module, module.exports, localRequire);
  return module.exports;
}

const slides = loadSource(path.join(src, 'pages/IdleScreen/slides.ts'));
const qr = (extra = {}) => ({ id: 'qr', kind: 'qr', enabled: true, title: 'Bảng QR', seconds: 20, ...extra });

test('catalog copy matches hcc-portal (tab "Văn bản thường gặp")', () => {
  const copy = fs.readFileSync(path.join(src, 'data/hccCatalog.json'), 'utf8');
  const portal = fs.readFileSync(path.join(repo, 'hcc-portal/data/catalog.json'), 'utf8');
  assert.deepEqual(JSON.parse(copy), JSON.parse(portal), 'Run: cp hcc-portal/data/catalog.json frontend/src/data/hccCatalog.json');
  assert.equal(slides.PROCEDURES.length, 20);
});

test('both boards share the first 18 ordered procedures, a custom selection and an empty selection', () => {
  const config = { slides: [qr()], procedures: null };
  const items = slides.selectedProcedures(config);
  assert.deepEqual(items, slides.PROCEDURES.slice(0, 18));
  assert.deepEqual(slides.buildFrames(config)[0].items, items);
  const custom = { id: 'custom-1', name: 'Mới', group: 'land', url: 'https://example.org/', selected: true, custom: true };
  config.procedures = [custom, { ...items[0], selected: false }];
  assert.deepEqual(slides.selectedProcedures(config), [custom]);
  assert.deepEqual(slides.buildFrames(config)[0].items, [custom]);
  assert.deepEqual(slides.selectedProcedures({ procedures: [] }), []);
});

test('disabled slides and unset videos are skipped', () => {
  const frames = slides.buildFrames({ procedures: null, slides: [
    qr(), qr({ id: 'off', enabled: false }),
    { id: 'v0', kind: 'video', enabled: true, title: 'Chưa chọn', video_id: null },
    { id: 'v1', kind: 'video', enabled: true, title: 'Video', video_id: 'abc' },
    { id: 'f', kind: 'feature', enabled: true, title: 'Chat', seconds: 12 },
  ] });
  assert.deepEqual(frames.map((f) => f.kind), ['qr', 'video', 'feature']);
});

test('board fits 18 guide codes in landscape and portrait and accommodates other counts', () => {
  assert.equal(slides.boardLayout(18, 1024, 640, false).cols, 6);
  assert.equal(slides.boardLayout(18, 1080, 1780, true).cols, 3);
  for (const n of [1, 2, 6, 15, 20, 100, 200]) {
    const { cols, rows, qr } = slides.boardLayout(n, 900, 550, false);
    assert(cols * rows >= n && cols * (rows - 1) < n && qr > 0);
  }
});

test('clock shows the next slide and rounded remaining seconds', () => {
  assert.equal(slides.clockText('Video hướng dẫn', 30, 1.2), 'Tiếp theo: Video hướng dẫn · 29 giây');
  assert.equal(slides.clockText('Bảng QR', 60, 59.9), 'Tiếp theo: Bảng QR · 1 giây');
  assert.equal(slides.clockText('Bảng QR', 5, 9), 'Tiếp theo: Bảng QR · 0 giây');
  assert.equal(slides.clockText('Bảng QR', Infinity, 0), 'Tiếp theo: Bảng QR');
});

test('procedure draft validates HTTPS domains without credentials', () => {
  assert(slides.procedureUrl(' https://example.org/path?id=1 '));
  for (const input of ['http://example.org', 'https:///path', 'https://localhost', 'https://127.0.0.1',
    'https://a:b@example.org', 'https://@example.org', 'https://example.org:70000']) {
    assert.equal(slides.procedureUrl(input), null, input);
  }
});

test('only public service portal links can be opened by touch; other links keep their QR code', () => {
  for (const url of ['https://dichvucong.gov.vn/x?formalityId=1', 'https://dangnhap.dichvucong.gov.vn/']) assert(slides.isOfficialUrl(url), url);
  for (const url of ['https://example.org/', 'https://fakedichvucong.gov.vn/', 'https://dichvucong.gov.vn.example.org/', 'http://dichvucong.gov.vn/', '']) {
    assert.equal(slides.isOfficialUrl(url), false, url);
  }
  const { createElement } = require('react');
  const { renderToStaticMarkup } = require('react-dom/server');
  // QrCode reads devicePixelRatio, which only a browser has.
  globalThis.window ??= { devicePixelRatio: 1 };
  const { ProcedureBoard } = loadSource(path.join(src, 'pages/IdleScreen/ProcedureBoard.tsx'));
  const render = (url) => renderToStaticMarkup(createElement(ProcedureBoard, { items: [{ id: 'p', name: 'Thủ tục', group: 'land', url, selected: true, custom: true }] }));
  assert.match(render('https://dichvucong.gov.vn/x'), /<a [^>]*href="https:\/\/dichvucong\.gov\.vn\/x"/);
  const external = render('https://example.org/');
  assert.doesNotMatch(external, /<a /);
  assert.match(external, /<svg/);
});

test('frontend tab names match admin-service', () => {
  const service = loadSource(path.join(src, 'services/idleScreenService.ts'));
  const models = fs.readFileSync(path.join(repo, 'admin-service/src/idle/models.py'), 'utf8');
  const python = models.match(/TAB_NAMES = \(([^)]*)\)/)[1].match(/'([^']+)'/g).map((s) => s.slice(1, -1));
  assert.deepEqual([...service.TAB_NAMES], python);
  assert.equal(service.videoUrl('a b'), 'http://admin.test/idle-screen/videos/a%20b');
});
