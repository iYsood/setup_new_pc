import { test, expect } from '@playwright/test';
import { open } from './helpers.js';

test('Arabic and English have the same strings', async ({ page }) => {
  await open(page);
  const diff = await page.evaluate(() => {
    const en = Object.keys(T.en), ar = Object.keys(T.ar);
    return {
      missingInArabic: en.filter(k => !(k in T.ar)),
      missingInEnglish: ar.filter(k => !(k in T.en)),
      // A function in one language and plain text in the other breaks counts like "3 missing".
      typeMismatch: en.filter(k => k in T.ar && typeof T.en[k] !== typeof T.ar[k]),
      empty: [...en.filter(k => T.en[k] === ''), ...ar.filter(k => T.ar[k] === '')],
    };
  });
  expect(diff).toEqual({ missingInArabic: [], missingInEnglish: [], typeMismatch: [], empty: [] });
});
