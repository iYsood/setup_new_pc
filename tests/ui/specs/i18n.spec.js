import { test, expect } from '@playwright/test';
import { readdirSync, readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { open } from './helpers.js';

// Every language file in ui-src/locales must match English: same keys, same {0} placeholders, nothing empty.
const dir = fileURLToPath(new URL('../../../src/D7M.Services/ui-src/locales/', import.meta.url));
const load = f => JSON.parse(readFileSync(dir + f, 'utf8'));
const en = load('en.json');
const langs = readdirSync(dir).filter(f => f.endsWith('.json') && f !== 'en.json');
const isPlural = v => v && typeof v === 'object' && !Array.isArray(v) && 'other' in v;
const holes = v => new Set((isPlural(v) ? Object.values(v).join(' ') : String(v)).match(/\{\d+\}/g) || []);
const same = (a, b) => a.size === b.size && [...a].every(x => b.has(x));

/** Problems in one value compared with English, as "path: what's wrong". */
function check(path, base, v, out) {
  if (v === undefined) return out.push(`${path}: missing`);
  if (isPlural(base) || isPlural(v)) {
    if (!(typeof v === 'string' || isPlural(v))) return out.push(`${path}: should be text or a plural object`);
    if (!same(holes(base), holes(v))) out.push(`${path}: placeholders ${[...holes(v)]} should be ${[...holes(base)]}`);
    if (isPlural(v) && Object.values(v).some(x => !x)) out.push(`${path}: empty plural form`);
    return;
  }
  if (Array.isArray(base)) {
    if (!Array.isArray(v) || v.length !== base.length) return out.push(`${path}: should be a list of ${base.length}`);
    return base.forEach((b, i) => check(`${path}[${i}]`, b, v[i], out));
  }
  if (base && typeof base === 'object') {
    if (!v || typeof v !== 'object') return out.push(`${path}: should be a group`);
    for (const k of Object.keys(base)) check(`${path}.${k}`, base[k], v[k], out);
    for (const k of Object.keys(v)) if (!(k in base)) out.push(`${path}.${k}: not in English`);
    return;
  }
  if (typeof v !== 'string' || !v.trim()) return out.push(`${path}: empty`);
  if (!same(holes(base), holes(v))) out.push(`${path}: placeholders ${[...holes(v)]} should be ${[...holes(base)]}`);
}

test('there are languages besides English', () => {
  expect(langs.length).toBeGreaterThan(0);
});

for (const f of langs) {
  test(`${f} has every English string, with the same placeholders`, () => {
    const l = load(f), out = [];
    expect(['ltr', 'rtl']).toContain(l._meta?.dir);
    expect(l._meta?.name).toBeTruthy();
    expect(l._meta?.short).toBeTruthy();
    for (const k of Object.keys(en)) if (k !== '_meta') check(k, en[k], l[k], out);
    for (const k of Object.keys(l)) if (!(k in en)) out.push(`${k}: not in English`);
    expect(out).toEqual([]);
  });
}

test('the language menu lists every language and switches to the one picked', async ({ page }) => {
  const errors = await open(page);
  await page.locator('#lang-btn').click();
  const items = page.locator('#lang-menu button');
  await expect(items).toHaveCount(langs.length + 1);
  for (const f of langs) {
    const code = f.slice(0, -5), l = load(f);
    if (!(await page.locator('#lang-menu').isVisible())) await page.locator('#lang-btn').click();
    await page.locator(`#lang-menu button[lang="${code}"]`).click();
    await expect(page.locator('html')).toHaveAttribute('lang', code);
    await expect(page.locator('html')).toHaveAttribute('dir', l._meta.dir);
    await expect(page.locator('#side')).toContainText(l.apps);
    await expect(page.locator('#lang-menu')).toHaveCount(0);
  }
  expect(errors).toEqual([]);
});

// All text lives in the language files, so the code may only name keys, and each key must exist.
const src = fileURLToPath(new URL('../../../src/', import.meta.url));
const code = ext => readdirSync(src, { recursive: true }).map(f => f.replaceAll('\\', '/'))
  .filter(f => f.endsWith(ext) && !/(^|\/)(obj|bin|node_modules|ui)\//.test(f)).map(f => [f, readFileSync(src + f, 'utf8')]);

test('every text key used in the C# code is in the language files, and every host string is used', () => {
  const files = code('.cs'), out = [], used = new Set();
  expect(files.length).toBeGreaterThan(20);
  for (const [f, text] of files) {
    // Txt.T("key", …), Txt.T(on ? "a" : "b"), new AppError("key", …) and, where the type is known, new("key", …).
    for (const [, args] of text.matchAll(/(?:Txt\.T|AppError)\(((?:[^()"]|\([^()]*\)|"[^"]*")*)/g)) {
      const first = args.split(',')[0].replace(/\("[^"]*"\)/g, '');
      for (const [, k] of first.matchAll(/"([^"]*)"/g)) {
        used.add(k);
        if (typeof (en.host[k] ?? en[k]) !== 'string') out.push(`${f}: no text for "${k}"`);
      }
    }
    for (const [, k] of text.matchAll(/new\("(msi\w+)"/g)) used.add(k);
  }
  expect(out).toEqual([]);
  expect(Object.keys(en.host).filter(k => !used.has(k))).toEqual([]);
});

test('errors shown to the user are not written in the C# code', () => {
  // Faults in D7M itself, which a user never sees in normal use, and messages that only go to the log.
  const internal = /Unknown |Blocked URL|Not a D7M folder|Not available on Linux|Invalid (package name|Flathub id)|isn't embedded|Couldn't create the window|no source repository/;
  const out = code('.cs').flatMap(([f, text]) => [...text.matchAll(/new (?!AppError)\w*Exception\(\s*\$?"([^"]*)"/g)].filter(m => !internal.test(m[1])).map(m => `${f}: ${m[1]}`));
  expect(out).toEqual([]);
});

test('every text key used in the TypeScript code is in English', () => {
  const out = [];
  for (const [f, text] of code('.ts'))
    for (const [, k] of text.matchAll(/\bt[f]?\('([A-Za-z]\w*)'\s*[,)]/g)) if (!(k in en)) out.push(`${f}: no text for '${k}'`);
  expect(out).toEqual([]);
});

test('every app category in apps.json has a name in English', () => {
  const catalog = JSON.parse(readFileSync(fileURLToPath(new URL('../../../src/D7M.Shared/apps.json', import.meta.url)), 'utf8'));
  expect(catalog.categories.filter(c => !en.cat[c])).toEqual([]);
});

// One font for every language and for numbers: IBM Plex Sans Arabic (Arabic, Latin and extended Latin in one family).
test('the UI font draws every character of every language', async ({ page }) => {
  await open(page);
  const text = [...new Set(readdirSync(dir).filter(f => f.endsWith('.json')).map(f => readFileSync(dir + f, 'utf8')).join('').replace(/\s/g, ''))].join('');
  const missing = await page.evaluate(async text => {
    const fam = getComputedStyle(document.documentElement).getPropertyValue('--font').split(',')[0].trim();
    await document.fonts.load(`16px ${fam}`, text);
    const c = document.createElement('canvas').getContext('2d');
    const w = (ch, fallback) => { c.font = `16px ${fam}, ${fallback}`; return c.measureText(ch).width; };
    // A character the font lacks falls back, and monospace and serif then give different widths.
    return [...text].filter(ch => /\p{L}|\p{N}/u.test(ch) && w(ch, 'monospace') !== w(ch, 'serif'));
  }, text);
  expect(missing).toEqual([]);
});

test('every element uses the one UI font, except the config-file editor', async ({ page }) => {
  for (const lang of ['en', 'ar']) {
    await open(page, { lang });
    for (const p of ['apps', 'services', 'php', 'drivers', 'systems', 'settings']) {
      await page.evaluate(p => go(p), p);
      await page.waitForTimeout(150);
      const odd = await page.evaluate(() => {
        const font = getComputedStyle(document.body).fontFamily;
        return [...new Set([...document.querySelectorAll('body *:not(i):not(svg *)')]
          .filter(e => !e.closest('.ed-gut, .ed-code') && e.textContent.trim())
          .map(e => getComputedStyle(e).fontFamily).filter(f => f !== font))];
      });
      expect(odd, `${lang} ${p}`).toEqual([]);
    }
  }
});
