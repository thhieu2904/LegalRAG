import assert from 'node:assert/strict';
import { readFile, readdir } from 'node:fs/promises';
import { defaultConfig, makeFrames, makePages, validConfig } from '../config.js';

const root = new URL('../', import.meta.url);
const source = JSON.parse(await readFile(new URL('../hcc-portal/data/catalog.json', root), 'utf8'));
const defaults = defaultConfig(source);
assert.ok(validConfig(defaults));
assert.deepEqual(defaults.items.map(({ id, name, group, url }) => ({ id, name, group, url })),
  source.items.map(({ id, name, group, url }) => ({ id, name, group, url })));
assert.equal(defaults.items.length, 20);
assert.ok(defaults.items.every((item, index) => item.selected === (index < 18) && !item.custom));
assert.equal(defaults.idleMinutes, 2);
assert.equal(defaults.countdownSeconds, 20);
assert.equal(defaults.pageSeconds, 20);
assert.equal(defaults.layout, 'single');
assert.equal(makePages(defaults)[0].items.length, 18);
const grouped = { ...defaults, layout: 'groups' };
assert.deepEqual(makePages(grouped).map(page => [page.name, page.items.length]), [['Hộ tịch', 9], ['Chứng thực', 4], ['Kinh doanh và Đất đai', 5]]);
const allSelected = { ...grouped, items: grouped.items.map(item => ({ ...item, selected: true })) };
assert.deepEqual(makePages(allSelected).map(page => page.items.length), [9, 5, 6]);
const noCivil = { ...grouped, items: grouped.items.map(item => ({ ...item, selected: item.selected && item.group !== 'civil' })) };
assert.deepEqual(makePages(noCivil).map(page => page.name), ['Chứng thực', 'Kinh doanh và Đất đai']);
assert.deepEqual(makeFrames(defaults).map(frame => [frame.id, frame.seconds ?? frame.mode]), [['s-qr', 30], ['s-video', 'full'], ['s-chat', 12], ['s-portal', 12], ['s-dvc', 12]]);
assert.deepEqual(makeFrames(grouped).slice(0, 3).map(frame => frame.seconds), [20, 20, 20]);
assert.ok(!validConfig({ ...defaults, slides: undefined }));
console.log('PASS: all 20 catalog records, 18 default QR selections, both layouts and the five-slide order.');

const dist = new URL('dist/', root);
try { await readdir(dist); } catch (error) {
  if (error.code !== 'ENOENT') throw error;
  await import('./build.mjs');
}
const builtCatalog = JSON.parse(await readFile(new URL('portal/data/catalog.json', dist), 'utf8'));
assert.deepEqual(builtCatalog, source, 'Built portal must contain the original catalog.');
assert.deepEqual(defaultConfig(builtCatalog), defaults);

async function scan(directory) {
  let count = 0;
  for (const entry of await readdir(directory, { withFileTypes: true })) {
    if (entry.isDirectory()) count += await scan(new URL(`${entry.name}/`, directory));
    else {
      const file = new URL(entry.name, directory);
      const body = await readFile(file);
      assert.doesNotMatch(body.toString('utf8'), /localhost|127\.0\.0\.1|\/api\//i, `Forbidden local integration: ${file.pathname}`);
      count++;
    }
  }
  return count;
}
assert.equal(await scan(dist), 27, 'Only the intended public files may be emitted.');
for (const file of ['huong-dan-mau.webm', 'chat.jpg', 'portal.jpg', 'portal-full.jpg']) {
  assert.deepEqual(await readFile(new URL(`assets/demo/${file}`, dist)), await readFile(new URL(`assets/demo/${file}`, root)));
}
console.log('PASS: 27 public files, original portal catalog and demo assets, no local hosts or API paths in dist.');
