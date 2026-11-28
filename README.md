<p align="center"><img src="src/D7M.Services/Assets/d7m-256.png" width="120" alt="D7M"></p>
<h1 align="center">D7M Services</h1>
<p align="center"><b>Fresh install. Fully loaded.</b><br>Set up a freshly formatted Windows PC in one go: apps, dev stack, drivers.</p>

<p align="center"><a href="design/brand.html">Brand</a> · <a href="design/app-mockup.html">Interactive mockup</a> · <a href="../../releases/latest">Download</a></p>

---

## What it does

- **Detects** what's already on the PC, then **downloads and installs** the rest silently from each vendor's official source, with live download and install progress.
- **Needs nothing else installed.** One self-contained `.exe` (.NET 8 bundled). It uses the WebView2 runtime that ships with Windows 11, and installs it itself if it's missing.
- **English (LTR) and Arabic (RTL)**, light and dark themes.

| App | Source | How |
|---|---|---|
| All-in-One Runtimes (VC++ 2005–2022, .NET, DirectX, OpenAL, XNA) | GitHub · BloopSmasher | Runs the package's four parts directly (its main script asks questions and reboots) |
| Python + pip | python.org | `PrependPath=1`, all users |
| Node.js + npm | nodejs.org (LTS) | MSI with real Windows Installer progress |
| Git | git-scm.com | Silent |
| MariaDB + HeidiSQL | mariadb.org (latest LTS) | MSI, `MariaDB` service, asks for the root password |
| Apache Lounge | apachelounge.com | `C:\Apache24`, `Apache2.4` service, mod_rewrite, `.htaccess` allowed |
| PHP 7.0 → latest | windows.php.net (live list) | Side by side in `C:\php\<version>`, pick the active one |
| Discord · Steam | Official | Silent |
| Atom (archived) · Pulsar | GitHub | Plus language packages (Lua, Rust, Kotlin, Vue, Blade, PowerShell…) |
| Visual Studio Community | visualstudio.microsoft.com | Workloads from Settings (default: .NET desktop + C++) |
| Microsoft 365 Apps | Office Deployment Tool | 64-bit, languages from Settings |

Plus **Composer** (`C:\composer`, on PATH, uses the active PHP) and **phpMyAdmin** (`C:\phpmyadmin`, served at `/phpmyadmin`). **Add app** puts any winget package on the list (Chrome, VS Code, 7-Zip, OBS, Docker…).

### Updates
Installed apps with newer versions show **Update available**; **Update all** upgrades them in place (Apache keeps `conf`, `htdocs` and `logs` and rolls back if the new build rejects your config; MariaDB upgrades within its series). D7M checks its own GitHub releases from Settings; for a private repo, add a read-only GitHub token (stored encrypted with Windows DPAPI).

### Hands-free mode
Installs everything (and optional updates) in one go, keeps the PC awake, restarts Windows when an installer needs it, continues after sign-in (a one-time logon task with the queue saved encrypted), and ends with a report (also saved under logs).

### Local sites
Create `myapp.test`-style sites: Apache virtual host, `hosts` entries, Laravel/Symfony `public` folder detection, and optional HTTPS with a trusted local certificate from mkcert. Every change is checked with `httpd -t` and rolled back if Apache rejects it.

### Windows tweaks
Reversible switches: file extensions, hidden files, classic context menu, taskbar left, no web results in Start, dark mode, Game Mode, raw mouse input, High performance power plan, long paths, Developer Mode. Plus optional removal of preinstalled Microsoft apps.

### PHP versions
`C:\php\current` is a junction to the active version and sits first in the system PATH. Switching repoints the junction and rewrites Apache's `LoadModule` (`php7_module` / `php_module`), then restarts Apache. Extensions can be toggled per version.

### Services
Start, stop and restart Apache and MariaDB, toggle start-with-Windows, see ports, uptime and port conflicts. The **live config editor** opens `httpd.conf`, `httpd-vhosts.conf`, `php.ini`, `my.ini` and the logs. Saving asks whether to restart now or later, Apache configs are tested with `httpd -t` first, and changes made by other editors trigger the same prompt. Tray icon included.

### Drivers
Reads the CPU, GPU and motherboard and offers the official tools: NVIDIA App, Intel Driver & Support Assistant, MSI Center, ASUS Armoury Crate (through winget), or the AMD / Gigabyte / ASRock download pages. It also lists and installs missing driver updates from Windows Update.

## Build

Requirements: .NET 8 SDK, Inno Setup 6 (`winget install JRSoftware.InnoSetup`).

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1 -Version 1.0.0
```

Output in `dist/`: `D7M-Services-Setup-<version>.exe` and a portable exe.

### Self-test
```powershell
D7MServices.exe --selftest report.json [--install-test]
```
Checks detection, hardware, services and every download source without changing the PC. `--install-test` also downloads PHP (newest, 8.4, 7.0) and Apache into a temp folder, runs them, and validates D7M's Apache + PHP config with `httpd -t`.

## Layout
```
src/D7M.Services/      WPF host + WebView2 UI
  Core/                catalog, installers, PHP, services, hardware, self-test
  ui/                  index.html, app.js, i18n.js, app.css, bundled fonts and icons
tools/IconGen/         renders the logo into .ico and installer artwork
installer/             Inno Setup script and artwork
design/                brand board and interactive mockup
```
