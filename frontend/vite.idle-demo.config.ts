import { defineConfig, mergeConfig } from 'vite';
import { viteSingleFile } from 'vite-plugin-singlefile';
import base from './vite.config';

// Builds dist-idle-demo/idle-demo.html: one self-contained file for reviewing the idle screen.
// scripts/build-idle-demo.mjs then inlines the logo and fonts that the app loads from /public.
export default mergeConfig(base, defineConfig({
  plugins: [viteSingleFile()],
  build: {
    outDir: 'dist-idle-demo',
    emptyOutDir: true,
    assetsInlineLimit: 100_000_000,
    rollupOptions: { input: 'idle-demo.html' },
  },
}));
