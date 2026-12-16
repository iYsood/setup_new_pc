# Languages

One JSON file per language, named by its code (`fr.json`, `ur.json`). It holds **all** the text D7M shows in that
language, so it's the only file to edit. `build.mjs` bundles every file in this folder into the UI, so a new file is a new
choice in the language menu, and the Windows and Linux apps embed the same files.

| Part of the file | Where the text shows | Used in the code as |
|---|---|---|
| `_meta` | The language's name, direction and title-bar letters | |
| `host` | Text from the C# side: errors, install steps, startup lines, the tray menu, folder pickers | `Txt.T("key")`, `new AppError("key")` |
| Everything else | The pages and windows of the app | `t('key')`, `tf('key', …)` |

Changes show after the next build. The activity log and install reports stay in English, so bug reports can be read by
everyone. The Windows setup program uses Inno Setup's own translations.

| File | Language | Direction | Status |
|---|---|---|---|
| `en.json` | English | LTR | Source text; every other file is checked against it |
| `ar.json` | العربية | RTL | Complete |
| `fr.json` | Français | LTR | Machine translated, native review welcome |
| `es.json` | Español | LTR | Machine translated, native review welcome |
| `tr.json` | Türkçe | LTR | Machine translated, native review welcome |
| `ur.json` | اردو | RTL | Machine translated, native review welcome |

To correct a translation, edit the value in the language's file and open a pull request. Keep the key, the
placeholders (`{0}`, `{1}`…) and any HTML tags.

## Adding a language

1. Copy `en.json` to `<code>.json`, where `<code>` is a BCP 47 language code (`de`, `pt-BR`).
2. Set `_meta`: `name` as the language calls itself (`Deutsch`), `dir` (`ltr` or `rtl`), and `short`, the 2–3 letters
   on the title-bar button.
3. Translate the values. Keep the keys, and keep `{0}`, `{1}`… and any HTML tags such as `<b>` in each string.
   Don't translate product names, paths or commands (Apache, winget, `httpd.conf`, `C:\php\current`).
4. Run the UI tests (`cd tests/ui; npx playwright test`). They fail on a missing or empty string, a lost placeholder,
   a character the UI font (IBM Plex) can't draw, or text that makes a page scroll sideways at the smallest window size.

## Plurals

A string with a count can be an object keyed by the language's plural forms, picked with `Intl.PluralRules` from the
first argument:

```json
"nVer": { "one": "{0} new version", "other": "{0} new versions" }
```

English and French use `one` and `other`; Arabic also has `zero`, `two`, `few` and `many`. A plain string is fine
where the language doesn't change the noun.

## Missing strings

A file may leave out strings; English shows in their place. The tests ask the languages shipped with D7M to be complete.
