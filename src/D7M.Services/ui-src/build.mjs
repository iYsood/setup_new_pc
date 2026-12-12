// Bundles the TypeScript UI into ../ui: app.js (the app) and mock.js (stand-in backend, loaded only outside the app).
// node build.mjs            minified build
// node build.mjs --watch    rebuilds on save, with source maps
import * as esbuild from 'esbuild';
import { fileURLToPath } from 'node:url';

const here = fileURLToPath(new URL('.', import.meta.url));

const watch = process.argv.includes('--watch');
const options = {
  absWorkingDir: here,
  entryPoints: { app: 'main.ts', mock: 'mock.ts' },
  outdir: '../ui',
  bundle: true,
  format: 'iife',
  // WebView2 is evergreen Chromium; Linux needs WebKitGTK 2.40 or later (Safari 16.4 level).
  target: ['chrome120', 'safari16.4'],
  minify: !watch,
  sourcemap: watch ? 'linked' : false,
  legalComments: 'none',
  charset: 'utf8',
  logLevel: 'info',
};

if (watch) await (await esbuild.context(options)).watch();
else await esbuild.build(options);
