import { test, expect } from '@playwright/test';
import { open, goTo } from './helpers.js';

test('the activity log keeps 2000 lines but only puts the visible rows in the page', async ({ page }) => {
  const errors = await open(page);
  await goTo(page, 'activity');
  await page.evaluate(() => {
    for (let i = 0; i < 2000; i++) onEvent('log', { time: `10:${String(i % 60).padStart(2, '0')}:00`, level: i % 7 ? 'i' : 'e', message: `line ${i}` });
  });
  const rows = page.locator('#log .lr');
  await expect(rows.first()).toHaveText(/line 1999/);          // newest first
  expect(await rows.count()).toBeLessThan(120);
  // Scroll to the end: the oldest line comes into view and the page still holds only a window of rows.
  await page.locator('#main').evaluate(m => { m.style.scrollBehavior = 'auto'; m.scrollTop = m.scrollHeight; });
  await expect(page.locator('#log .lr', { hasText: /^.*line 0$/ })).toBeVisible();
  expect(await rows.count()).toBeLessThan(120);
  // A new line while scrolled down doesn't re-render the page or lose the scroll position.
  const top = await page.locator('#main').evaluate(m => m.scrollTop);
  await page.evaluate(() => onEvent('log', { time: '11:00:00', level: 's', message: 'line new' }));
  expect(await page.locator('#main').evaluate(m => m.scrollTop)).toBe(top);
  expect(await page.evaluate(() => S.log.length)).toBe(2000);
  expect(errors).toEqual([]);
});

test('light mode turns off motion and can be chosen in settings', async ({ page }) => {
  const errors = await open(page);
  await goTo(page, 'settings');
  const html = page.locator('html');
  const seg = page.locator('.set-row', { hasText: 'Performance' }).locator('.seg button');
  await seg.nth(1).click();                                     // Light
  await expect(html).toHaveAttribute('data-lite', '');
  expect(await page.evaluate(() => S.settings.lite)).toBe('on');
  const dur = await page.locator('.btn').first().evaluate(e => getComputedStyle(e).transitionDuration);
  expect(dur.split(',').every(d => parseFloat(d) === 0)).toBe(true);
  await seg.nth(2).click();                                     // Full
  await expect(html).not.toHaveAttribute('data-lite');
  expect(errors).toEqual([]);
});

test('auto light mode turns on for a PC with 4 threads', async ({ page }) => {
  await page.addInitScript(() => Object.defineProperty(navigator, 'hardwareConcurrency', { get: () => 4 }));
  await open(page);
  await expect(page.locator('html')).toHaveAttribute('data-lite', '');
});
