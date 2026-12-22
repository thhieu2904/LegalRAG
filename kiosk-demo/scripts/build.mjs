import { copyFile, mkdir, readFile, rm } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import { execFileSync } from 'node:child_process';

const root = new URL('../', import.meta.url);
const portal = new URL('../hcc-portal/', root);
const dist = new URL('dist/', root);
const stage = new URL('.build/portal/', root);

const portalFiles = [
  'index.html', 'styles.css', 'app.js', 'catalog.js', 'icons.js', 'data/catalog.json',
  'assets/logo-hcc.jpg', 'assets/fonts/BeVietnamPro-Regular.ttf',
  'assets/fonts/BeVietnamPro-SemiBold.ttf', 'assets/fonts/BeVietnamPro-Bold.ttf',
  'assets/fonts/OFL.txt', 'assets/licenses/lucide.txt',
];
const demoFiles = [
  'index.html', 'styles.css', 'kiosk.js', 'config.js', 'board.js', 'videos.js',
  'admin/index.html', 'admin/admin.js', 'admin/admin.css',
  'vendor/qrcode-generator.js', 'assets/licenses/qrcode-generator.txt',
  'assets/demo/huong-dan-mau.webm', 'assets/demo/chat.jpg', 'assets/demo/portal.jpg', 'assets/demo/portal-full.jpg',
];

async function copyFiles(files, from, to) {
  for (const file of files) {
    const output = new URL(file, to);
    await mkdir(new URL('.', output), { recursive: true });
    await copyFile(new URL(file, from), output);
  }
}

// Existing portal builds can be copied verbatim. In a clean checkout or when
// the build is stale, run its original build in an isolated kiosk directory.
let portalDist = new URL('dist/', portal);
try {
  for (const file of portalFiles) {
    const source = await readFile(new URL(file, portal));
    const built = await readFile(new URL(file, portalDist));
    if (!source.equals(built)) throw new Error(`Stale portal file: ${file}`);
  }
} catch (error) {
  console.log(`Building a read-only snapshot of hcc-portal (${error.code ?? error.message}).`);
  await copyFiles([...portalFiles, 'scripts/build.mjs', 'package.json'], portal, stage);
  execFileSync(process.execPath, [fileURLToPath(new URL('scripts/build.mjs', stage))], { stdio: 'inherit' });
  portalDist = new URL('dist/', stage);
}

await rm(dist, { recursive: true, force: true });
await copyFiles(demoFiles, root, dist);
await copyFiles(portalFiles, portalDist, new URL('portal/', dist));
console.log(`Built ${demoFiles.length + portalFiles.length} public files: ${fileURLToPath(dist)}`);
