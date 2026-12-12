import { expect } from '@playwright/test';
import { readdirSync, readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const localeDir = fileURLToPath(new URL('../../../src/D7M.Services/ui-src/locales/', import.meta.url));
/** Every UI language: code, name and text direction, read from ui-src/locales. */
export const LANGS = readdirSync(localeDir).filter(f => f.endsWith('.json')).sort()
  .map(f => ({ code: f.slice(0, -5), ...JSON.parse(readFileSync(localeDir + f, 'utf8'))._meta }));

export const PAGES = ['apps', 'services', 'sites', 'php', 'drivers', 'systems', 'tweaks', 'activity', 'settings'];

/** Opens the UI and fails the test on any script error or console error. */
export async function open(page, { lang, query } = {}) {
  const errors = [];
  page.on('pageerror', e => errors.push(`pageerror: ${e.message}`));
  page.on('console', m => { if (m.type() === 'error') errors.push(`console: ${m.text()}`); });
  page.on('requestfailed', r => errors.push(`request failed: ${r.url()}`));
  page.on('response', r => { if (r.status() >= 400) errors.push(`HTTP ${r.status()}: ${r.url()}`); });
  await page.goto(query ? '/?' + query : '/');
  await expect(page.locator('#win')).not.toHaveClass(/booting/, { timeout: 15_000 });
  if (lang && lang !== await page.evaluate(() => S.lang)) {
    await page.evaluate(l => setLang(l), lang);
    await expect(page.locator('html')).toHaveAttribute('lang', lang);
  }
  return errors;
}

export async function goTo(page, p) {
  await page.evaluate(p => go(p), p);
  await expect(page.locator('#main')).not.toBeEmpty();
}

/** Text the user would see that came from a missing string or a bad template. */
export async function brokenText(page) {
  const text = await page.locator('#win').innerText();
  return ['undefined', 'NaN', '[object Object]', 'null%'].filter(w => text.includes(w));
}
