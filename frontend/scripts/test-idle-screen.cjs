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
const qr = (extra = {}) => ({ id: 'qr', kind: 'qr', enabled: true, title: 'Bảng QR', seconds: 20, hidden_procedures: [], ...extra });

test('catalog copy matches hcc-portal (tab "Văn bản thường gặp")', () => {
  const copy = fs.readFileSync(path.join(src, 'data/hccCatalog.json'), 'utf8');
  const portal = fs.readFileSync(path.join(repo, 'hcc-portal/data/catalog.json'), 'utf8');
  assert.deepEqual(JSON.parse(copy), JSON.parse(portal), 'Run: cp hcc-portal/data/catalog.json frontend/src/data/hccCatalog.json');
  assert.equal(slides.PROCEDURES.length, 20);
});

test('QR board is split into scannable group pages with every procedure once', () => {
  const frames = slides.buildFrames([qr()]);
  assert(frames.length >= 3, `expected several pages, got ${frames.length}`);
  const ids = frames.flatMap((f) => f.items.map((p) => p.id));
  assert.equal(ids.length, 20);
  assert.equal(new Set(ids).size, 20);
  for (const frame of frames) {
    assert(frame.items.length <= slides.MAX_QR_PER_PAGE, `${frame.heading} has ${frame.items.length} codes`);
    assert.equal(frame.pages, frames.length);
    assert.equal(frame.seconds, 20);
  }
  // Every group's procedures stay on pages labelled with that group.
  for (const frame of frames)
    for (const item of frame.items) assert(frame.heading.includes(slides.groupName(item.group)));
});

test('hidden procedures and disabled or empty slides are left out', () => {
  const hidden = slides.PROCEDURES.filter((p) => p.group !== 'land').map((p) => p.id);
  const frames = slides.buildFrames([
    qr({ hidden_procedures: hidden }),
    qr({ id: 'off', enabled: false }),
    { id: 'v0', kind: 'video', enabled: true, title: 'Chưa chọn', video_id: null, max_seconds: 0, sound: false },
    { id: 'v1', kind: 'video', enabled: true, title: 'Video', video_id: 'abc', max_seconds: 0, sound: false },
    { id: 'f', kind: 'feature', enabled: true, title: 'Chat', description: '', points: [], tab_name: 'Chat AI', icon: 'chat', seconds: 9 },
  ]);
  assert.deepEqual(frames.map((f) => f.kind), ['qr', 'video', 'feature']);
  assert(frames[0].items.every((p) => p.group === 'land'));
  assert.equal(slides.frameSeconds(frames[1]), Infinity, 'video with no limit runs to its end');
  assert.equal(slides.frameSeconds({ ...frames[1], slide: { ...frames[1].slide, max_seconds: 30 } }), 30);
  assert.equal(slides.frameSeconds(frames[2]), 9);
  assert.deepEqual(slides.buildFrames([qr({ hidden_procedures: slides.PROCEDURES.map((p) => p.id) })]), []);
});

test('a large group is split evenly, not into a full page and a leftover', () => {
  const many = Array.from({ length: 10 }, (_, i) => ({ id: `p${i}`, name: `P${i}`, group: 'civil', url: 'https://x', order: i }));
  assert.deepEqual(slides.groupPages(many).map((p) => p.length), [5, 5]);
});

test('frontend tab names match admin-service', () => {
  const service = loadSource(path.join(src, 'services/idleScreenService.ts'));
  const models = fs.readFileSync(path.join(repo, 'admin-service/src/idle/models.py'), 'utf8');
  const python = models.match(/TAB_NAMES = \(([^)]*)\)/)[1].match(/'([^']+)'/g).map((s) => s.slice(1, -1));
  assert.deepEqual([...service.TAB_NAMES], python);
  assert.equal(service.videoUrl('a b'), 'http://admin.test/idle-screen/videos/a%20b');
});
