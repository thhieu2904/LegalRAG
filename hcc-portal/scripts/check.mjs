import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { validateCatalog } from '../catalog.js';

const root = new URL('../', import.meta.url);
const catalog = validateCatalog(JSON.parse(await readFile(new URL('data/catalog.json', root), 'utf8')));
assert.equal(catalog.items.length, 20, 'The agreed scope contains exactly 20 procedures.');
assert.deepEqual(catalog.items.map((item) => item.order), Array.from({ length: 20 }, (_, i) => i + 1), 'Keep the source order.');
assert.equal(catalog.organization, 'Trung tâm Phục vụ hành chính công xã Long Phú');
for (const group of catalog.groups) {
  assert.ok(catalog.items.some((item) => item.group === group.id), 'No empty filter groups.');
}

const sourceUrl = new URL('../docs/planning/HCC_PORTAL_DESKTOP_BRIEF.md', root);
// This check uses the original planning file when run inside the LegalRAG workspace.
try {
  const source = await readFile(sourceUrl, 'utf8');
  const rows = [...source.matchAll(/^\|\s*(\d+)\s*\|\s*([^|]+?)\s*\|\s*(https:\/\/[^|]+?)\s*\|\s*$/gm)];
  assert.equal(rows.length, 20);
  for (const [index, row] of rows.entries()) {
    assert.equal(catalog.items[index].name, row[2].trim(), `Source label at position ${index + 1}`);
    assert.equal(catalog.items[index].url, row[3].trim(), `Exact URL and procedure IDs at position ${index + 1}`);
  }
  console.log('PASS: all 20 names, full URLs and procedure IDs match the supplied source.');
} catch (error) {
  if (error.code !== 'ENOENT') throw error;
  console.log('NOT RUN: source comparison (planning file is outside this standalone folder).');
}

const html = await readFile(new URL('index.html', root), 'utf8');
assert.match(html, /Trung tâm Phục vụ hành chính công/);
assert.match(html, /Xã Long Phú/);
assert.match(html, /get\('desktop'\) === '1'/);
for (const file of ['index.html', 'app.js', 'catalog.js', 'data/catalog.json']) {
  const content = await readFile(new URL(file, root), 'utf8');
  assert.doesNotMatch(content, /localhost|127\.0\.0\.1|\/api\/|Chatbot|WebView2|quét căn cước|bản tạm|demo/i, 'No local integrations or placeholder labels in public assets.');
}
console.log('PASS: 20-item scope, branding, source order and standalone public assets.');
