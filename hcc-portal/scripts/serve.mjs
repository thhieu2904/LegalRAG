import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';

const root = new URL(process.argv.includes('--dist') ? '../dist/' : '../', import.meta.url);
const port = Number(process.env.PORT ?? 3010);
const files = new Set(['index.html', 'styles.css', 'app.js', 'catalog.js', 'icons.js', 'data/catalog.json', 'assets/logo-hcc.jpg', 'assets/fonts/BeVietnamPro-Regular.ttf', 'assets/fonts/BeVietnamPro-SemiBold.ttf', 'assets/fonts/BeVietnamPro-Bold.ttf', 'assets/fonts/OFL.txt', 'assets/licenses/lucide.txt']);
const types = { html: 'text/html; charset=utf-8', css: 'text/css; charset=utf-8', js: 'text/javascript; charset=utf-8', json: 'application/json; charset=utf-8', jpg: 'image/jpeg', ttf: 'font/ttf', txt: 'text/plain; charset=utf-8' };

const server = createServer(async (request, response) => {
  try {
    if (!['GET', 'HEAD'].includes(request.method)) {
      response.writeHead(405, { Allow: 'GET, HEAD' }).end();
      return;
    }
    const pathname = decodeURIComponent(new URL(request.url, 'http://127.0.0.1').pathname);
    const file = pathname === '/' ? 'index.html' : pathname.slice(1);
    if (!files.has(file)) {
      response.writeHead(404).end('Not found');
      return;
    }
    const content = await readFile(new URL(file, root));
    response.writeHead(200, { 'Content-Type': types[file.split('.').at(-1)], 'Cache-Control': 'no-store', 'X-Content-Type-Options': 'nosniff' });
    response.end(request.method === 'HEAD' ? undefined : content);
  } catch {
    response.writeHead(404).end('Not found');
  }
});

server.listen(port, '127.0.0.1', () => console.log(`Local: http://127.0.0.1:${port}/`));
server.on('error', (error) => {
  console.error(error.message);
  process.exitCode = 1;
});
for (const signal of ['SIGINT', 'SIGTERM']) {
  process.on(signal, () => server.close(() => process.exit(0)));
}
