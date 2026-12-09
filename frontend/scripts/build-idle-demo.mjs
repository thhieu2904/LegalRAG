// npm run build:idle-demo -> dist-idle-demo/idle-demo.html (opens straight from disk).
import { execSync } from 'node:child_process';
import { readFileSync, writeFileSync } from 'node:fs';

execSync('npx vite build --config vite.idle-demo.config.ts', { stdio: 'inherit' });

const out = new URL('../dist-idle-demo/idle-demo.html', import.meta.url);
const dataUri = (file, type) => `data:${type};base64,${readFileSync(new URL(`../public/${file}`, import.meta.url)).toString('base64')}`;
let html = readFileSync(out, 'utf8');
const swaps = {
  '/LOGO_HCC.jpg': dataUri('LOGO_HCC.jpg', 'image/jpeg'),
  '/fonts/be-vietnam-pro/BeVietnamPro-Regular.ttf': dataUri('fonts/be-vietnam-pro/BeVietnamPro-Regular.ttf', 'font/ttf'),
  '/fonts/be-vietnam-pro/BeVietnamPro-SemiBold.ttf': dataUri('fonts/be-vietnam-pro/BeVietnamPro-SemiBold.ttf', 'font/ttf'),
  '/fonts/be-vietnam-pro/BeVietnamPro-Bold.ttf': dataUri('fonts/be-vietnam-pro/BeVietnamPro-Bold.ttf', 'font/ttf'),
};
// CSS urls come out as ./fonts/..., JSX src stays /LOGO_HCC.jpg: swap both spellings.
for (const [path, uri] of Object.entries(swaps)) html = html.split(`.${path}`).join(uri).split(path).join(uri);
writeFileSync(out, html);
console.log(`idle-demo.html: ${(html.length / 1024 / 1024).toFixed(1)} MB`);
