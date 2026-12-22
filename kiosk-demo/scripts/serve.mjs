import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';
import { extname, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

if (!process.argv.includes('--dist')) await import('./build.mjs');
const root = fileURLToPath(new URL('../dist/', import.meta.url));
const port = Number(process.env.PORT ?? 3020);
const mime = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript; charset=utf-8', '.css': 'text/css; charset=utf-8', '.json': 'application/json; charset=utf-8', '.jpg': 'image/jpeg', '.ttf': 'font/ttf', '.txt': 'text/plain; charset=utf-8', '.webm': 'video/webm' };

const server = createServer(async (request, response) => {
  try {
    if (!['GET', 'HEAD'].includes(request.method)) return response.writeHead(405).end();
    let path = decodeURIComponent(new URL(request.url, 'http://127.0.0.1').pathname);
    if (['/admin', '/portal'].includes(path)) return response.writeHead(302, { Location: path + '/' }).end();
    if (path.endsWith('/')) path += 'index.html';
    const file = resolve(root, '.' + path);
    if (!file.startsWith(resolve(root) + sep) || !mime[extname(file)]) return response.writeHead(404).end();
    const content = await readFile(file);
    const headers = { 'Content-Type': mime[extname(file)], 'Cache-Control': 'no-store', 'X-Content-Type-Options': 'nosniff', 'Content-Length': content.length };
    if (extname(file) === '.webm') {
      headers['Accept-Ranges'] = 'bytes';
      if (request.headers.range) {
        const range = /^bytes=(\d*)-(\d*)$/.exec(request.headers.range);
        const start = range?.[1] ? Number(range[1]) : Math.max(0, content.length - Number(range?.[2]));
        const end = range?.[1] && range[2] ? Math.min(Number(range[2]), content.length - 1) : content.length - 1;
        if (!range || (!range[1] && !range[2]) || start >= content.length || start > end) return response.writeHead(416, { 'Content-Range': `bytes */${content.length}` }).end();
        const slice = content.subarray(start, end + 1);
        response.writeHead(206, { ...headers, 'Content-Length': slice.length, 'Content-Range': `bytes ${start}-${end}/${content.length}` });
        return response.end(request.method === 'HEAD' ? undefined : slice);
      }
    }
    response.writeHead(200, headers);
    response.end(request.method === 'HEAD' ? undefined : content);
  } catch {
    response.writeHead(404).end('Không tìm thấy trang.');
  }
});
server.listen(port, '127.0.0.1', () => console.log(`Local: http://127.0.0.1:${port}/`));
