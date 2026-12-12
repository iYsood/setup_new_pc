// Bundles the TypeScript UI into ../ui: app.js (the app) and mock.js (stand-in backend, loaded only outside the app).
// node build.mjs            minified build
// node build.mjs --watch    rebuilds on save, with source maps
import * as esbuild from 'esbuild';
import { readdir } from 'node:fs/promises';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = fileURLToPath(new URL('.', import.meta.url));

const watch = process.argv.includes('--watch');

// import { LOCALES } from 'd7m:locales' gives every locales/*.json, keyed by file name, so adding a language is adding a file.
const locales = {
  name: 'locales',
  setup(build) {
    build.onResolve({ filter: /^d7m:locales$/ }, () => ({ path: 'locales', namespace: 'd7m-locales' }));
    build.onLoad({ filter: /.*/, namespace: 'd7m-locales' }, async () => {
      const dir = join(here, 'locales');
      const files = (await readdir(dir)).filter(f => f.endsWith('.json')).sort();
      return {
        contents: files.map((f, i) => `import l${i} from ${JSON.stringify(join(dir, f))};`).join('\n')
          + `\nexport const LOCALES = { ${files.map((f, i) => `${JSON.stringify(f.slice(0, -5))}: l${i}`).join(', ')} };`,
        resolveDir: here,
        watchDirs: [dir],
      };
    });
  },
};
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
  plugins: [locales],
};

if (watch) await (await esbuild.context(options)).watch();
else await esbuild.build(options);
