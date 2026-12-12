import { expect } from '@playwright/test';

export const PAGES = ['apps', 'services', 'sites', 'php', 'drivers', 'systems', 'tweaks', 'activity', 'settings'];

/** Opens the UI and fails the test on any script error or console error. */
export async function open(page, { lang } = {}) {
  const errors = [];
  page.on('pageerror', e => errors.push(`pageerror: ${e.message}`));
  page.on('console', m => { if (m.type() === 'error') errors.push(`console: ${m.text()}`); });
  page.on('requestfailed', r => errors.push(`request failed: ${r.url()}`));
  page.on('response', r => { if (r.status() >= 400) errors.push(`HTTP ${r.status()}: ${r.url()}`); });
  await page.goto('/');
  await expect(page.locator('#win')).not.toHaveClass(/booting/, { timeout: 15_000 });
  if (lang && lang !== await page.evaluate(() => S.lang)) {
    await page.locator('#lang-btn').click();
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
