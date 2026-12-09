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

test('QR board shows every procedure on one page, ordered by group', () => {
  const frames = slides.buildFrames([qr()]);
  assert.equal(frames.length, 1);
  const ids = frames[0].items.map((p) => p.id);
  assert.equal(ids.length, 20);
  assert.equal(new Set(ids).size, 20);
  const order = slides.PROCEDURE_GROUPS.map((g) => g.id);
  const ranks = frames[0].items.map((p) => order.indexOf(p.group));
  assert.deepEqual(ranks, [...ranks].sort((x, y) => x - y));
  assert.equal(frames[0].seconds, 20);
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

test('board grid is even: no stray last row', () => {
  assert.deepEqual(slides.boardGrid(18), { cols: 6, rows: 3 });
  assert.deepEqual(slides.boardGrid(20), { cols: 5, rows: 4 });
  assert.deepEqual(slides.boardGrid(12), { cols: 4, rows: 3 });
  assert.deepEqual(slides.boardGrid(15), { cols: 5, rows: 3 });
  for (let n = 1; n <= 30; n++) {
    const { cols, rows } = slides.boardGrid(n);
    assert(cols * rows >= n && cols * (rows - 1) < n, `${n} → ${cols}×${rows}`);
  }
});

test('frontend tab names match admin-service', () => {
  const service = loadSource(path.join(src, 'services/idleScreenService.ts'));
  const models = fs.readFileSync(path.join(repo, 'admin-service/src/idle/models.py'), 'utf8');
  const python = models.match(/TAB_NAMES = \(([^)]*)\)/)[1].match(/'([^']+)'/g).map((s) => s.slice(1, -1));
  assert.deepEqual([...service.TAB_NAMES], python);
  assert.equal(service.videoUrl('a b'), 'http://admin.test/idle-screen/videos/a%20b');
});
