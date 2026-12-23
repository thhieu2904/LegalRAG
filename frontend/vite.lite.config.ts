import { cpSync, renameSync } from 'node:fs';
import path from 'node:path';
import { defineConfig, mergeConfig } from 'vite';
import base from './vite.config';

// Pages for the lite kiosk edition: posted procedures, guide videos, idle screen and its admin app.
// The Windows apps serve the output themselves; the normal build does not use this file.
const outDir = 'dist-lite';

export default mergeConfig(base, defineConfig({
  define: { 'import.meta.env.VITE_LITE': 'true' },
  publicDir: false,
  build: { outDir, emptyOutDir: true, rollupOptions: { input: 'lite.html' } },
  plugins: [{
    name: 'lite-output',
    closeBundle() {
      const out = path.resolve(import.meta.dirname, outDir);
      renameSync(path.join(out, 'lite.html'), path.join(out, 'index.html'));
      for (const item of ['LOGO_HCC.jpg', 'idle']) cpSync(path.resolve(import.meta.dirname, 'public', item), path.join(out, item), { recursive: true });
    },
  }],
}));
