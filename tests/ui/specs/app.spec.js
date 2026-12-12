import { test, expect } from '@playwright/test';
import { open, goTo, brokenText, PAGES, LANGS } from './helpers.js';

for (const { code: lang, name, dir } of LANGS) {
  test.describe(`${name} (${lang})`, () => {
    test('boots without errors', async ({ page }) => {
      const errors = await open(page, { lang });
      await expect(page.locator('html')).toHaveAttribute('dir', dir);
      await expect(page.locator('#side .nav').first()).toBeVisible();
      expect(errors).toEqual([]);
    });

    for (const p of PAGES) {
      test(`${p} page renders cleanly`, async ({ page }) => {
        const errors = await open(page, { lang });
        await goTo(page, p);
        // Let the page's own data load (services refresh, PHP list, log) settle.
        await page.waitForTimeout(400);
        expect(await brokenText(page)).toEqual([]);
        expect(errors).toEqual([]);
      });
    }

    test('no page scrolls sideways at the smallest window size', async ({ page }) => {
      await page.setViewportSize({ width: 1080, height: 680 });
      await open(page, { lang });
      for (const p of PAGES) {
        await goTo(page, p);
        const overflow = await page.evaluate(() => {
          const root = document.scrollingElement, main = document.getElementById('main');
          return { page: root.scrollWidth - root.clientWidth, main: main.scrollWidth - main.clientWidth };
        });
        expect(overflow, `${p} overflows sideways`).toEqual({ page: 0, main: 0 });
      }
    });
  });
}

test('the side menu opens every page', async ({ page }) => {
  const errors = await open(page);
  const items = page.locator('#side .nav');
  const n = await items.count();
  expect(n).toBeGreaterThan(5);
  for (let i = 0; i < n; i++) {
    await items.nth(i).click();
    await expect(items.nth(i)).toHaveAttribute('aria-current', 'page');
  }
  expect(errors).toEqual([]);
});

test('language menu switches to Arabic and back, and closes with Escape', async ({ page }) => {
  await open(page);
  await page.locator('#lang-btn').click();
  await page.locator('#lang-menu button[lang="ar"]').click();
  await expect(page.locator('html')).toHaveAttribute('dir', 'rtl');
  await expect(page.locator('#side')).toContainText('البرامج');
  await page.locator('#lang-btn').click();
  await expect(page.locator('#lang-menu')).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(page.locator('#lang-menu')).toHaveCount(0);
  await page.locator('#lang-btn').click();
  await page.locator('#lang-menu button[lang="en"]').click();
  await expect(page.locator('html')).toHaveAttribute('dir', 'ltr');
  await expect(page.locator('#side')).toContainText('Apps');
});

test('theme button switches to dark and back', async ({ page }) => {
  await open(page);
  // The colors fade, so wait for each one to settle instead of reading it mid-transition.
  const bg = () => page.evaluate(() => getComputedStyle(document.getElementById('win')).backgroundColor);
  const before = await page.locator('html').getAttribute('data-theme');
  const startBg = await bg();
  await page.locator('#theme-btn').click();
  await expect(page.locator('html')).not.toHaveAttribute('data-theme', before);
  await expect.poll(bg).not.toBe(startBg);
  await page.locator('#theme-btn').click();
  await expect(page.locator('html')).toHaveAttribute('data-theme', before);
  await expect.poll(bg).toBe(startBg);
});

test('search narrows the app list', async ({ page }) => {
  await open(page);
  await goTo(page, 'apps');
  const all = await page.locator('#main').innerText();
  await page.locator('#search').fill('python');
  await expect(page.locator('#main')).toContainText('Python');
  const filtered = await page.locator('#main').innerText();
  expect(filtered).not.toContain('Steam');
  expect(filtered.length).toBeLessThan(all.length);
});

test('every control has an accessible name', async ({ page }) => {
  await open(page);
  for (const p of PAGES) {
    await goTo(page, p);
    const unnamed = await page.evaluate(() => [...document.querySelectorAll('button, [role=button], input, select, textarea')]
      .filter(el => el.offsetParent !== null)
      .filter(el => !(el.getAttribute('aria-label') || el.getAttribute('title') || el.innerText.trim() || el.labels?.length || el.getAttribute('placeholder')))
      .map(el => el.outerHTML.slice(0, 120)));
    expect(unnamed, `unnamed controls on ${p}`).toEqual([]);
  }
});

test('Add app shows the catalog by category and adds an app with its icon', async ({ page }) => {
  const errors = await open(page);
  await page.evaluate(() => openAddApp());
  const chips = page.locator('.chips button');
  await expect(chips.first()).toHaveText('All');
  await expect(page.locator('.modal .grp')).toHaveCount(await chips.count() - 1);   // one group per category under All
  await chips.filter({ hasText: 'Browsers' }).click();
  await expect(page.locator('.modal .grp')).toHaveText(['Browsers']);
  const firefox = page.locator('.modal .li', { hasText: 'Firefox' });
  await expect(firefox.locator('.ti-brand-firefox')).toBeVisible();
  await firefox.getByRole('button').click();
  await expect(firefox.locator('.pill.ok')).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(page.locator('.app', { hasText: 'Firefox' }).locator('.ti-brand-firefox')).toBeVisible();
  expect(errors).toEqual([]);
});

test('app names keep their own direction in Arabic (Notepad++ stays "Notepad++")', async ({ page }) => {
  await open(page, { lang: 'ar' });
  await page.evaluate(() => { S.aa = { q: '', results: null, busy: false, cat: 'all', added: new Set(), suggested: [{ id: 'Notepad++.Notepad++', name: 'Notepad++', icon: 'ti-file-text', cat: 'dev' }] }; openModal('aa'); });
  const name = page.locator('.modal .li h4 bdi');
  // Without <bdi>, right-to-left text moves "++" to the left of "Notepad".
  await expect(name).toBeVisible();
  const plusOffset = await name.evaluate(async e => {
    await document.fonts.ready;   // measure with the real font, not a fallback that is about to be swapped
    const r = document.createRange(); r.setStart(e.firstChild, 7); r.setEnd(e.firstChild, 9);
    return r.getBoundingClientRect().left - e.getBoundingClientRect().left;
  });
  expect(plusOffset).toBeGreaterThan(20);
});

test('at startup a new version is offered: update now, or skip until next time', async ({ page }) => {
  const errors = await open(page, { query: 'upd=1' });
  const m = page.locator('.modal');
  await expect(m.locator('h2')).toHaveText('A new version of D7M is out');
  await expect(m.locator('.m-h p')).toHaveText('You have 1.0.0. Version 1.0.1 is ready to download.');
  await expect(m.locator('.upd-news li')).toHaveText(['Windows 7 final updates in a folder or USB drive.', 'Windows tweaks: 38 settings.']);
  await m.getByRole('button', { name: 'Skip for now' }).click();
  await expect(m).toHaveCount(0);
  await expect(page.locator('#status .sb-upd')).toHaveText('Update 1.0.1');   // still one click away
  await page.evaluate(() => { S.upd = { busy: false }; openModal('upd'); });
  await m.getByRole('button', { name: 'Update now' }).click();
  await expect(m.locator('#upd-st')).toHaveText('Downloading update · 40%');
  await expect(m.locator('.m-f .btn').first()).toBeDisabled();
  expect(errors).toEqual([]);
});

test('the update window shows the Arabic notes in Arabic, and nothing opens when there is no update', async ({ page }) => {
  await open(page, { query: 'upd=1', lang: 'ar' });
  await expect(page.locator('.modal .upd-news li')).toHaveText(['آخر تحديثات Windows 7.', '38 إعداد لويندوز.']);
  await open(page);
  await page.waitForTimeout(1200);   // longer than the mock's update check
  await expect(page.locator('.modal')).toHaveCount(0);
});

test('auto-update: mode in Settings, and a status-bar button when a new version is ready', async ({ page }) => {
  const errors = await open(page);
  await goTo(page, 'settings');
  const modes = page.locator('.set-row', { hasText: 'Automatic updates' }).locator('.seg button');
  await expect(modes).toHaveText(['Automatic', 'Notify only', 'Off']);
  await expect(modes.first()).toHaveClass(/on/);
  await modes.nth(1).click();
  await expect(modes.nth(1)).toHaveClass(/on/);
  expect(await page.evaluate(() => S.settings.autoUpdate)).toBe('notify');

  // A background check found 9.9.0 and downloaded it.
  await page.evaluate(() => EVENTS.selfState({ current: '1.0.0', latest: '9.9.0', available: true, ready: true, kind: 'setup', mode: 'auto' }));
  await expect(page.locator('#status .sb-upd')).toHaveText('Restart and update');
  await expect(page.locator('.set-row', { hasText: 'D7M Services updates' })).toContainText('Version 9.9.0 is downloaded');
  // Only out, not downloaded yet (notify mode): the button names the version.
  await page.evaluate(() => EVENTS.selfState({ current: '1.0.0', latest: '9.9.0', available: true, ready: false }));
  await expect(page.locator('#status .sb-upd')).toHaveText('Update 9.9.0');
  await page.evaluate(() => EVENTS.selfState({ current: '1.0.0', latest: '1.0.0', available: false }));
  await expect(page.locator('#status .sb-upd')).toHaveCount(0);
  expect(errors).toEqual([]);
});

test.describe('OS check', () => {
  const cards = page => page.locator('.os-card h3');
  test('Windows and Linux each get a tab with their own best pick', async ({ page }) => {
    await open(page);
    await goTo(page, 'systems');
    await expect(page.locator('.os-tabs button')).toHaveCount(2);
    await expect(cards(page)).toHaveText(['Windows 11', 'Windows 11 LTSC 2024', 'Windows 10 LTSC 2021', 'Windows 10', 'Windows 7']);
    await expect(page.locator('.os-hero h3 bdi')).toHaveText('Windows 11');
    await expect(page.locator('.os-bar .seg button')).toHaveCount(3);   // everyday, gaming, development: no "older PC" tab
    await page.locator('.os-tabs button').nth(1).click();
    await expect(cards(page)).toHaveText(['Ubuntu', 'Debian', 'Fedora']);
    await expect(page.locator('.os-hero h3 bdi')).toHaveText('Ubuntu');
  });

  test('an old PC gets the right Windows', async ({ page }) => {
    await open(page, { query: 'pc=old' });   // Core 2 Duo with NX, 2 GB
    await goTo(page, 'systems');
    await expect(page.locator('.os-hero h3 bdi')).toHaveText('Windows 10 LTSC 2021');
    await expect(page.locator('.os-card.no h3')).toHaveText(['Windows 11', 'Windows 11 LTSC 2024']);
  });

  test('a PC without NX can only run Windows 7, and D7M saves its final updates', async ({ page }) => {
    await open(page, { query: 'pc=nonx' });   // 1 GB, so the 32-bit edition is picked
    await goTo(page, 'systems');
    await expect(page.locator('.os-hero h3 bdi')).toHaveText('Windows 7');
    await expect(page.locator('.os-card:not(.no) h3')).toHaveText(['Windows 7']);
    await page.locator('.os-hero .os-acts button').click();
    const m = page.locator('.modal');
    await expect(m.locator('.w7-list b')).toHaveText(['KB976932', 'KB3020369', 'KB3125574', 'KB4490628', 'KB4474419', 'KB4536952', 'KB4534310']);
    await expect(m.locator('.w7-row .seg button.on')).toHaveText('32-bit');
    await m.locator('.hf-opt input').uncheck();   // the disc already has SP1
    await expect(m.locator('.w7-list b')).toHaveCount(6);
    await m.locator('.m-f .btn.pri').click();
    await expect(m.locator('.w7-done')).toContainText('D7M-Win7-Updates-x86');
    await expect(m.locator('.w7-done')).toContainText('Install-Updates.cmd');
  });
});

test('Windows tweaks: seven groups and a find box', async ({ page }) => {
  await open(page);
  await goTo(page, 'tweaks');
  await expect(page.locator('.tw-group')).toHaveCount(7);
  await expect(page.locator('.tw-chips button')).toHaveCount(8);   // All + one per group
  await page.locator('.tw-chips button', { hasText: 'Gaming' }).click();
  await expect(page.locator('.tw-group h3')).toHaveText(['Gaming']);
  await page.locator('.tw-chips button').first().click();
  await expect(page.locator('.tw-group')).toHaveCount(7);
  await page.locator('#tw-q').fill('num lock');
  await expect(page.locator('#main .tw-row h4')).toHaveText(['Num Lock on at startup']);
  await expect(page.locator('#tw-q')).toBeFocused();
  await page.locator('#tw-q').fill('zzzz');
  await expect(page.locator('#main .card.empty')).toBeVisible();
});
