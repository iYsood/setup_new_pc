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

test('every app category in apps.json has a name in English', () => {
  const catalog = JSON.parse(readFileSync(fileURLToPath(new URL('../../../src/D7M.Shared/apps.json', import.meta.url)), 'utf8'));
  expect(catalog.categories.filter(c => !en.cat[c])).toEqual([]);
});
