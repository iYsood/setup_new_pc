# Contributing to D7M Services

Thanks for helping. Bug reports, translations, new apps for the catalog and code changes are all welcome.

## Reporting a bug

Open an [issue](https://github.com/iYsood/setup_new_pc/issues/new/choose) using the bug report template. These help most:

- **Version:** the D7M version (in the status bar) and your Windows or Linux version.
- **Steps:** what you did and what happened.
- **Log:** the activity log. Use **Activity → Open log folder**, or `%LOCALAPPDATA%\D7M Services\logs` on Windows and `~/.config/d7m-services` on Linux.
- **Self-test:** `D7MServices.exe --selftest report.json` writes a read-only report of detection, services and download sources. Check it for anything you'd rather not share before you attach it.

For a security problem, don't open an issue. Follow [SECURITY.md](SECURITY.md).

## Setting up

You need:

- the .NET 10 SDK
- Node.js 20 or newer
- for the installer, Inno Setup 6

```powershell
git clone https://github.com/iYsood/setup_new_pc.git
cd setup_new_pc
dotnet build D7M.slnx                       # also builds the UI (runs npm ci the first time)
dotnet build src/D7M.Services -p:D7MAsInvoker=true   # try the window without the admin prompt
```

To work on the UI in a browser against a mock backend, run `node tests/ui/serve.mjs` and `npm run watch` in `src/D7M.Services/ui-src`.

## Making a change

1. Branch from `main`.
2. Keep changes focused: one fix or feature per pull request.
3. Run the tests:
   ```powershell
   dotnet test --solution D7M.slnx
   cd tests/ui; npx playwright test
   ```
   If you changed something that could be trimmed away (reflection, JSON, new resources), also run `powershell -ExecutionPolicy Bypass -File tests/trim-check.ps1`.
4. Open a pull request and fill in the template. CI runs the unit tests, the UI tests on Chromium and WebKit, the Linux build, and the trim check.

### Code style

- **C#:** latest C# with nullable on, and the build must stay free of warnings.
- **UI:** TypeScript checked by `npm run check`.
- **Comments:** say why, not what.
- **Commands:** arguments go as a list, never as a string built for a shell. Anything that reaches a command line (package ids, paths, versions) is validated first.

### User-facing text

All text lives in `src/D7M.Services/ui-src/locales`, one file per language. Don't write text in the code; the tests look for it.

- Add every new string to `en.json`. Text shown by the C# side goes in its `host` group.
- In TypeScript use `t('key')` or `tf('key', …)`. In C# use `Txt.T("key", …)`, and `throw new AppError("key", …)` for an error the user should read. Log lines stay in English.
- Add it to the other languages too; the UI tests fail if a language is missing a string.
- If you can't translate a string, put the English text in and say so in the pull request.

## Translations

Corrections from native speakers are especially welcome for French, Spanish, Turkish and Urdu, which were machine translated. Edit the value in the language's JSON file, and keep the key, the placeholders (`{0}`) and any HTML tags.

To add a new language, see [`locales/README.md`](src/D7M.Services/ui-src/locales/README.md).

## Adding an app to the catalog

**Add app** reads [`src/D7M.Shared/apps.json`](src/D7M.Shared/apps.json). Each entry has:

- a name
- a [Tabler icon](https://tabler.io/icons) (`ti-…`)
- one of the listed categories
- a winget id, a Flathub id, or both

Before you add an app, check its ids:

```powershell
winget show --id Publisher.App -e
```

```sh
curl -s https://flathub.org/api/v2/appstream/org.example.App
```

The unit tests then check that ids are unique and well formed, that the category exists, and that the icon is in the bundled icon font.

## Releasing (maintainers)

1. Set `<Version>` in both `.csproj` files and add the version to [CHANGELOG.md](CHANGELOG.md).
2. Run `build.ps1 -Version <version>`.
3. Create a GitHub release tagged `v<version>` with every file from `dist/`. Installed copies update themselves from the newest release, so check the file names match what `UpdateCore.Pick` expects.
