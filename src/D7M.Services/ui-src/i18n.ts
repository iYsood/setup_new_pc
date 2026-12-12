/* UI strings. Each language is a JSON file in locales/ (see locales/README.md); build.mjs bundles every file there.
   English is complete; any string another language doesn't have yet falls back to English. */
import { LOCALES } from 'd7m:locales';

export type Strings = Record<string, any>;
export interface LocaleMeta { name: string; dir: 'ltr' | 'rtl'; short: string }

/** Every language as written in its file, keyed by code (en, ar, …). */
export const T: Record<string, Strings> = LOCALES;
export const LANGS = Object.keys(T).sort((a, b) => (a === 'en' ? -1 : b === 'en' ? 1 : a === 'ar' ? -1 : b === 'ar' ? 1 : a.localeCompare(b)));
export const meta = (lang: string): LocaleMeta => (T[lang] || T.en)._meta;
export const dirOf = (lang: string) => meta(lang).dir;

// A plural string is an object keyed by Intl.PluralRules categories (zero, one, two, few, many, other).
const isPlural = (v: unknown): v is Record<string, string> => !!v && typeof v === 'object' && !Array.isArray(v) && 'other' in v;

const merged = new Map<string, Strings>();
/** The strings for a language with English filling the gaps, one level deep (desc, grp and tw are maps). */
export function strings(lang: string): Strings {
  let s = merged.get(lang);
  if (!s) {
    const own = T[lang] || {};
    s = { ...T.en };
    for (const [k, v] of Object.entries(own)) {
      const base = T.en[k];
      s[k] = v && base && typeof v === 'object' && typeof base === 'object' && !Array.isArray(v) && !isPlural(v) ? { ...base, ...v } : v;
    }
    merged.set(lang, s);
  }
  return s;
}

const rules = new Map<string, Intl.PluralRules>();
/** Fills {0}, {1}, … with args. A plural string picks its form from the first argument. */
export function fmt(lang: string, s: unknown, args: unknown[]): string {
  if (isPlural(s)) {
    let r = rules.get(lang);
    if (!r) rules.set(lang, r = new Intl.PluralRules(lang));
    s = s[r.select(Number(args[0]))] ?? s.other;
  }
  return String(s ?? '').replace(/\{(\d+)\}/g, (_, i) => String(args[+i] ?? ''));
}
