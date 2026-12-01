import { mkdirSync } from 'node:fs';
import { spawnSync } from 'node:child_process';
import { createRequire } from 'node:module';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const qaDir = dirname(fileURLToPath(import.meta.url));
const frontend = resolve(qaDir, '../../../frontend');
const runtime = join(qaDir, '.runtime');
const require = createRequire(join(frontend, 'package.json'));

for (const name of Object.keys(process.env)) {
  if (/^VITE_/i.test(name)) delete process.env[name];
}
Object.assign(process.env, {
  VITE_ADMIN_SERVICE_URL: 'http://127.0.0.1:19001',
  VITE_API_BASE_URL: 'http://127.0.0.1:19001',
  VITE_QUERY_SERVICE_URL: 'http://127.0.0.1:19002',
  VITE_FORM_SERVICE_URL: 'http://127.0.0.1:19015',
  VITE_STORAGE_SERVICE_URL: 'http://127.0.0.1:19010',
});

mkdirSync(runtime, { recursive: true });
process.chdir(frontend);
const { build, createServer, loadConfigFromFile } = await import(pathToFileURL(require.resolve('vite')).href);
const action = process.argv[2];
const command = action === 'build-frontend' ? 'build' : 'serve';
const mode = command === 'build' ? 'production' : 'development';
// Vite's runner avoids a temp module in frontend/node_modules. Supply the
// config's directory because the runner does not inject it like the bundler does.
globalThis.__dirname = frontend;
const original = await loadConfigFromFile({ command, mode }, join(frontend, 'vite.config.ts'),
  frontend, undefined, undefined, 'runner');
delete globalThis.__dirname;
const config = {
  ...original.config,
  root: frontend,
  configFile: false,
  envFile: false,
  cacheDir: join(runtime, 'vite-cache'),
  server: { host: '127.0.0.1', port: 3106, strictPort: true, open: false },
};

if (action === 'build-frontend') {
  for (const project of ['app', 'node']) {
    const result = spawnSync(process.execPath, [
      require.resolve('typescript/bin/tsc'), '-p', `tsconfig.${project}.json`,
      '--incremental', '--tsBuildInfoFile', join(runtime, `${project}.tsbuildinfo`),
    ], { stdio: 'inherit' });
    if (result.error) throw result.error;
    if (result.status !== 0) process.exit(result.status ?? 1);
  }
  await build({ ...config, build: { outDir: join(runtime, 'frontend-build'), emptyOutDir: true } });
} else if (action === 'frontend') {
  const server = await createServer(config);
  await server.listen();
  server.printUrls();
} else {
  throw new Error('Use frontend or build-frontend.');
}
