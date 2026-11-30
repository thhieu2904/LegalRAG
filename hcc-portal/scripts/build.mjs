import { copyFile, mkdir, readFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import { validateCatalog } from '../catalog.js';

const root = new URL('../', import.meta.url);
validateCatalog(JSON.parse(await readFile(new URL('data/catalog.json', root), 'utf8')));
const files = ['index.html', 'styles.css', 'app.js', 'catalog.js', 'icons.js', 'data/catalog.json', 'assets/logo-hcc.jpg', 'assets/fonts/BeVietnamPro-Regular.ttf', 'assets/fonts/BeVietnamPro-SemiBold.ttf', 'assets/fonts/BeVietnamPro-Bold.ttf', 'assets/fonts/OFL.txt', 'assets/licenses/lucide.txt'];
for (const file of files) {
  const output = new URL(`dist/${file}`, root);
  await mkdir(new URL('.', output), { recursive: true });
  await copyFile(new URL(file, root), output);
}
console.log(`Built ${files.length} static files: ${fileURLToPath(new URL('dist/', root))}`);
