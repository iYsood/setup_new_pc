<p align="center"><img src="src/D7M.Services/Assets/d7m-256.png" width="120" alt="D7M"></p>
<h1 align="center">D7M Services</h1>
<p align="center"><b>Fresh install. Fully loaded.</b><br>Set up a freshly formatted PC in one go: apps, dev stack, drivers. Runs on Windows and Linux, and tells you which OS fits your hardware.</p>

<p align="center"><a href="design/brand.html">Brand</a> · <a href="design/app-mockup.html">Interactive mockup</a> · <a href="../../releases/latest">Download</a></p>

---

## What it does

- **Detects** what's already on the PC, then **downloads and installs** the rest silently from each vendor's official source, with live download and install progress.
- **Needs nothing else installed.** One self-contained, trimmed `.exe` of about 15 MB (.NET 10 bundled, no WPF or WinForms: a plain Win32 window hosts WebView2). It uses the WebView2 runtime that ships with Windows 11, and installs it itself if it's missing. x64 and ARM64.
- **Six languages**: English, Arabic (RTL), French, Spanish, Turkish and Urdu (RTL), picked from the title bar. Light and dark themes, and a light mode for older PCs.
- **One typeface** (IBM Plex) for every language and for numbers.
- **Automatic updates** from this repo's GitHub releases: D7M checks every 6 hours, downloads the new version, checks it against GitHub's SHA-256, and installs it when you close the app (or on *Restart and update*). An installed copy runs the new setup; a portable copy swaps its own exe; Linux swaps its binary. Settings has *Automatic*, *Notify only* and *Off*. While the repo is private, a copy needs a GitHub token to see new versions.

| App | Source | How |
|---|---|---|
| All-in-One Runtimes (VC++ 2005–2022, .NET, DirectX, OpenAL, XNA) | GitHub · BloopSmasher | Runs the package's four parts directly (its main script asks questions and reboots) |
| Python + pip | python.org | `PrependPath=1`, all users |
| Node.js + npm | nodejs.org (LTS) | MSI with real Windows Installer progress |
| Git | git-scm.com | Silent |
| MariaDB + HeidiSQL | mariadb.org (latest LTS) | MSI, `MariaDB` service, asks for the root password |
| Apache Lounge | apachelounge.com | `C:\Apache24`, `Apache2.4` service, mod_rewrite, `.htaccess` allowed |
| PHP 7.0 → latest | windows.php.net (live list) | Side by side in `C:\php\<version>`, pick the active one |
| Steam | Official | Silent |
| Atom (archived) · Pulsar | GitHub | Plus language packages (Lua, Rust, Kotlin, Vue, Blade, PowerShell…) |
| Visual Studio Community | visualstudio.microsoft.com | Workloads from Settings (default: .NET desktop + C++) |
| Microsoft 365 Apps | Office Deployment Tool | 64-bit, languages from Settings |

Plus **Composer** (`C:\composer`, on PATH, uses the active PHP) and **phpMyAdmin** (`C:\phpmyadmin`, served at `/phpmyadmin`). **Add app** offers about 55 more apps in 10 categories (browsers, developer tools, chat, media, design, game stores, office, utilities, hardware info, security), and can put any other winget package on the list. On Linux the same catalog comes from Flathub. The catalog is `src/D7M.Shared/apps.json`.

### OS install check (Systems)
Reads the firmware (UEFI or Legacy BIOS, GPT or MBR), Secure Boot, TPM, CPU, memory, disks and graphics, then checks every option against it: **Windows 11, Windows 10, Ubuntu LTS, Linux Mint, Fedora Workstation, Pop!_OS and Xubuntu**. Each gets a pass / note / fail line per requirement (for example *TPM 2.0*, *supported CPU*, *Secure Boot with an NVIDIA driver*, *kernel new enough for this GPU*) and a score. Pick what the PC is for (everyday, gaming, development, older PC) and D7M shows the best overall pick, the best Windows and the best Linux, why, an official download link, and what to do before installing (USB stick, backup, dual-boot layout, switching to UEFI, turning on TPM or virtualization). It works the same on both hosts. Try it headless with `D7MServices.exe --probe probe.json` or `d7m-services --probe`.

### Updates
Installed apps with newer versions show **Update available**; **Update all** upgrades them in place (Apache keeps `conf`, `htdocs` and `logs` and rolls back if the new build rejects your config; MariaDB upgrades within its series). D7M checks its own GitHub releases from Settings; for a private repo, add a read-only GitHub token (stored encrypted with Windows DPAPI).

### Hands-free mode
Installs everything (and optional updates) in one go, keeps the PC awake, restarts Windows when an installer needs it, continues after sign-in (a one-time logon task with the queue saved encrypted), and ends with a report (also saved under logs).

**Drivers first** (on by default): on a Dell, Lenovo or HP PC it installs the maker's tool and runs it with no window (Dell Command | Update `dcu-cli`, Lenovo System Update `tvsu /CM`, HP Image Assistant for HP business models), then installs every driver Windows Update offers, before any app. Driver packages only: BIOS and firmware are left to you. Other PCs get the Windows Update drivers.

### Local sites
Create `myapp.test`-style sites: Apache virtual host, `hosts` entries, Laravel/Symfony `public` folder detection, and optional HTTPS with a trusted local certificate from mkcert. Every change is checked with `httpd -t` and rolled back if Apache rejects it.

### Windows tweaks
Reversible switches: file extensions, hidden files, classic context menu, taskbar left, no web results in Start, dark mode, Game Mode, raw mouse input, High performance power plan, long paths, Developer Mode. Plus optional removal of preinstalled Microsoft apps.

### PHP versions
`C:\php\current` is a junction to the active version and sits first in the system PATH. Switching repoints the junction and rewrites Apache's `LoadModule` (`php7_module` / `php_module`), then restarts Apache. Extensions can be toggled per version.

### Services
Start, stop and restart Apache and MariaDB, toggle start-with-Windows, see ports, uptime and port conflicts. **phpMyAdmin** has its own card when installed: open it, turn its `/phpmyadmin` alias on or off (Apache is tested and rolled back if it rejects the change), and edit `config.inc.php` and its Apache alias in the same editor. Status refreshes update only the values that changed, so the page never flashes. The **live config editor** opens `httpd.conf`, `httpd-vhosts.conf`, `php.ini`, `my.ini` and the logs. Saving asks whether to restart now or later, Apache configs are tested with `httpd -t` first, and changes made by other editors trigger the same prompt. Tray icon included.

**Restart banner.** Any change that only applies after a restart (a PHP extension, a saved config file, a security option, an edit by another program) pins a banner to the top of every page: it names the service, lists what changed, and has a **Restart now** button. It goes away once the service restarts.

**Security & firewall.** One switch per option, each tested before it is kept (Apache changes are rolled back if `httpd -t` fails):

| Apache | MariaDB |
|---|---|
| Block other devices in Windows Firewall (inbound rule for `httpd.exe`) | Block other devices in Windows Firewall |
| Listen on `127.0.0.1` only (`httpd.conf`, `httpd-ssl.conf`, local sites) | `bind-address=127.0.0.1` |
| Hide versions: `ServerTokens Prod`, no signature, no `X-Powered-By`, `expose_php = Off` | `local_infile=0` (no `LOAD DATA LOCAL`) |
| Safe headers (`nosniff`, `SAMEORIGIN`, referrer policy) and `TraceEnable Off` | |
| No folder listings in `htdocs` | |

Apache options live in `conf/extra/d7m-security.conf`. Firewall rules leave `localhost` working, because Windows never filters loopback traffic. **Turn all on** applies every option in one go.

**MariaDB root password.** Change it from the MariaDB card or the security card: D7M checks the current password, then changes every `root` account. Neither password appears in a command line or the log.

### Drivers
Reads the CPU, GPU and motherboard and offers the official tools: NVIDIA App, Intel Driver & Support Assistant, MSI Center, ASUS Armoury Crate, and for laptops and prebuilt PCs Dell Command | Update, Lenovo System Update and HP Support Assistant (through winget), or the AMD / Gigabyte / ASRock / Acer download pages. It also lists and installs missing driver updates from Windows Update.

## Linux
The same app and UI run on Linux in a native window (Photino on WebKitGTK). D7M picks the distribution's package manager (**apt, dnf, pacman or zypper**) and installs:

| App | Linux source |
|---|---|
| Python + pip, Node.js + npm, Git, Composer | distribution packages |
| Apache, MariaDB | distribution packages, enabled and started with systemd |
| PHP | distribution packages with the Apache module and common extensions |
| Visual Studio Code, Pulsar, Steam | Flathub (per-user) |

**Add app** searches Flathub. Root steps go through `pkexec`, so your desktop asks for the password once per install. The Services page controls Apache and MariaDB through `systemctl` and edits their config files (`apache2.conf` / `httpd.conf`, `php.ini`, the MariaDB `.cnf`), testing Apache with `apachectl -t` before a restart. The OS check page works as on Windows. PHP version switching, local sites, drivers and Windows tweaks are Windows-only.

Needs: x64 or ARM64, WebKitGTK 4.1 and GTK 3 (Ubuntu 22.04+, Debian 12+, Fedora, Arch, openSUSE), polkit. `install.sh` installs these and adds D7M to the app menu:

```sh
tar -xzf d7m-services-<version>-linux-x64.tar.gz
cd d7m-services-<version>-linux-x64 && ./install.sh
```

## Build

Requirements: .NET 10 SDK (or newer), Node.js 20 or newer (builds the UI), Inno Setup 6 (`winget install JRSoftware.InnoSetup`).

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1 -Version 1.0.0
```

Output in `dist/`: `D7M-Services-Setup-<version>.exe`, portable exes for x64 and ARM64, and `d7m-services-<version>-linux-x64.tar.gz` / `-linux-arm64.tar.gz` (binary, `install.sh`, desktop entry, icon). The Linux build is cross-published from Windows; build only it with `-LinuxOnly`, or skip it with `-NoLinux`. On Linux: `dotnet publish src/D7M.Services.Linux -c Release`.

### UI
The UI is TypeScript in `src/D7M.Services/ui-src`, bundled by esbuild into one `ui/app.js`. Building either app builds it (the first build runs `npm ci`). While working on the UI:
```powershell
cd src/D7M.Services/ui-src; npm run watch   # rebuilds on save, with source maps
npm run check                              # type-check only
```
Open `src/D7M.Services/ui/index.html` through `node tests/ui/serve.mjs` to see it in a browser with the mock backend.

### Languages
UI strings live in `src/D7M.Services/ui-src/locales`, one JSON file per language; English is complete and fills any gap in the others. To add a language, copy `en.json` to `<code>.json`, set its `_meta` and translate the values (see `locales/README.md`). The next build includes it, and the UI tests check it has every string with the same placeholders.

### Tests
```powershell
dotnet test --solution D7M.slnx            # engine + shared unit tests (xUnit)
cd tests/ui; npm ci; npx playwright install chromium webkit; npx playwright test
```
The unit tests cover the code that edits config files: Apache `httpd.conf` PHP wiring, local-site vhosts, security options, port detection, `php.ini` defaults and `my.ini` reading. The UI tests open every page in every language against the mock backend in Chromium (WebView2) and WebKit (WebKitGTK), and fail on any script error, missing translation, sideways scrolling at the smallest window size, or unlabeled control. GitHub Actions runs both on every push and pull request. `build.ps1` runs the unit tests before it publishes (skip with `-SkipTests`).

The Windows exe is trimmed. `tests/trim-check.ps1` publishes it trimmed and untrimmed, runs `--selftest` with both and fails if their reports differ (CI runs it too). To try the real window without the admin prompt, build with `dotnet build src/D7M.Services -p:D7MAsInvoker=true`: the UI works, while installs and system changes fail without admin.

### Self-test
```powershell
D7MServices.exe --selftest report.json [--install-test]
```
Checks detection, hardware, services, the OS-check probe, every download source and that every Atom/Pulsar package still exists in the registry, without changing the PC. On Linux, `d7m-services --selftest report.json` reports the distribution, package manager, detected apps, services and probe. `--install-test` also downloads PHP (newest, 8.4, 7.0) and Apache into a temp folder, runs them, and validates D7M's Apache + PHP config with `httpd -t`.

## Layout
```
src/D7M.Services/      Windows: Win32 window (Host/) hosting WebView2, bridge, tray
  Core/                catalog, installers, PHP, services, hardware, OS probe, self-test
  ui-src/              shared UI source in TypeScript; `dotnet build` type-checks it and bundles it with esbuild into ui/app.js
  ui/                  what the hosts serve: index.html, app.css, fonts, icons, and the built app.js
src/D7M.Services.Linux/  Linux: Photino host, apt/dnf/pacman/zypper + Flathub, systemd, OS probe
src/D7M.Shared/        probe model used by both hosts
tools/IconGen/         renders the logo into .ico and installer artwork
tests/D7M.Tests/        unit tests for the Windows engine
tests/D7M.Shared.Tests/ unit tests for the shared code (runs on Windows and Linux)
tests/ui/               Playwright tests for the UI against the mock backend
installer/             Inno Setup script and artwork; linux/ has install.sh and the desktop entry
design/                brand board and interactive mockup
```
