<p align="center"><img src="src/D7M.Services/Assets/d7m-256.png" width="112" alt="D7M logo"></p>

<h1 align="center">D7M Services</h1>

<p align="center">
  <b>Fresh install. Fully loaded.</b><br>
  Set up a freshly formatted PC in one go: apps, a local web stack, drivers and Windows tweaks.<br>
  It runs on Windows and Linux, and tells you which OS fits your hardware.
</p>

<p align="center">
  <a href="https://github.com/iYsood/setup_new_pc/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/iYsood/setup_new_pc?label=release&color=6d4aff"></a>
  <a href="https://github.com/iYsood/setup_new_pc/actions/workflows/ci.yml"><img alt="CI" src="https://github.com/iYsood/setup_new_pc/actions/workflows/ci.yml/badge.svg?branch=main"></a>
  <img alt="Platforms" src="https://img.shields.io/badge/platforms-Windows%20%7C%20Linux-6d4aff">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512bd4">
  <img alt="Languages" src="https://img.shields.io/badge/UI-6%20languages-2ea44f">
  <a href="LICENSE"><img alt="MIT license" src="https://img.shields.io/badge/license-MIT-blue"></a>
</p>

<p align="center">
  <a href="https://github.com/iYsood/setup_new_pc/releases/latest"><b>Download</b></a> ·
  <a href="#features">Features</a> ·
  <a href="#install">Install</a> ·
  <a href="#build-from-source">Build</a> ·
  <a href="CHANGELOG.md">Changelog</a> ·
  <a href="CONTRIBUTING.md">Contributing</a>
</p>

<p align="center"><img src="docs/images/apps-light.png" width="860" alt="The Apps page: PC readiness, download size and estimated time above a grid of apps with install and update buttons"></p>

---

## Contents

- [Why D7M](#why-d7m)
- [Install](#install)
- [Features](#features)
- [Linux](#linux)
- [Languages](#languages)
- [Command line](#command-line)
- [Build from source](#build-from-source)
- [Tests](#tests)
- [Project layout](#project-layout)
- [License](#license)
- [Credits](#credits)

## Why D7M

After a format you reinstall the same things every time, in the same order, from a dozen websites. D7M does it in one window:

- **It sees what's already installed** and installs the rest silently, from each vendor's official source, showing live download and install progress.
- **It needs nothing installed first.** The Windows app is one self-contained `.exe` of about 15 MB: .NET 10 is built in, and a plain Win32 window hosts WebView2. If the WebView2 runtime is missing, D7M installs it. Builds for x64 and ARM64.
- **It works without you.** In hands-free mode it installs drivers first, then every app, restarts Windows when an installer needs it, picks up again after you sign in, and ends with a report.
- **It's light on older PCs.** Light mode turns off animations and effects. It turns on by itself on weak hardware, and while the window is hidden, D7M gives back memory.

## Install

Download from the [latest release](https://github.com/iYsood/setup_new_pc/releases/latest):

| File | For |
|---|---|
| `D7M-Services-Setup-<version>.exe` | Windows 10 1809+ or 11, x64: installer with Start menu entry and uninstaller |
| `D7M-Services-<version>-portable.exe` | Windows x64: one file, no install |
| `D7M-Services-<version>-arm64-portable.exe` | Windows on ARM64 |
| `d7m-services-<version>-linux-x64.tar.gz` | Linux x64 (see [Linux](#linux)) |
| `d7m-services-<version>-linux-arm64.tar.gz` | Linux ARM64 |

D7M runs as administrator on Windows, because it installs software and services. Every release lists the SHA-256 of each file.

> [!NOTE]
> The files aren't code-signed yet, so Windows SmartScreen may warn on the first run. Choose **More info → Run anyway**.

### Staying up to date

D7M updates itself from this repository's releases. It checks each time it opens and then every 6 hours. When a new version is out at startup, a window shows what's new and offers **Update now** or **Skip for now**; skipping asks again at the next start. In automatic mode D7M also downloads the new version and checks it against the SHA-256 GitHub lists for the file; if the digest is missing or doesn't match, nothing is installed. The update installs when you close D7M, or right away with **Restart and update** in the status bar.

- **Installed copy:** runs the new setup silently.
- **Portable copy:** swaps its own `.exe`, taking the ARM64 build on ARM64.
- **Linux:** swaps its binary.

**Settings → Automatic updates** offers *Automatic* (the default), *Notify only* and *Off*. *Off* also turns off the check at startup.

## Features

### Apps

| App | Source | Notes |
|---|---|---|
| All-in-One Runtimes (VC++ 2005–2022, .NET, DirectX, OpenAL, XNA) | GitHub · BloopSmasher | Runs the package's four parts directly, with no questions and no reboot |
| Python + pip | python.org | Added to PATH for all users |
| Node.js + npm | nodejs.org (LTS) | MSI with real Windows Installer progress |
| Git | git-scm.com | Silent |
| MariaDB + HeidiSQL | mariadb.org (latest LTS) | `MariaDB` service; asks for the root password |
| Apache Lounge | apachelounge.com | `C:\Apache24`, `Apache2.4` service, `mod_rewrite`, `.htaccess` allowed |
| PHP 7.0 → latest | windows.php.net (live list) | Side by side in `C:\php\<version>`; you pick the active one |
| Atom (archived) | GitHub | Plus language packages (Lua, Rust, Kotlin, Vue, Blade, PowerShell…) |
| Visual Studio Community | visualstudio.microsoft.com | Workloads from Settings (default: .NET desktop + C++) |
| Microsoft 365 Apps | Office Deployment Tool | 64-bit, languages from Settings |
| Steam | Official | Silent |

Also **Composer** (`C:\composer`, on PATH, runs on the active PHP) and **phpMyAdmin** (`C:\phpmyadmin`, served at `/phpmyadmin`).

**Add app** offers about 55 more apps in 10 categories: browsers, developer tools, chat, media, design, game stores, office, utilities, hardware info and security. It can also add any other winget package, and on Linux the same catalog comes from Flathub. The catalog is one file, [`src/D7M.Shared/apps.json`](src/D7M.Shared/apps.json).

Installed apps with a newer version show **Update available**, and **Update all** upgrades them in place:

- **Apache** keeps `conf`, `htdocs` and `logs`, and rolls back if the new build rejects your config.
- **MariaDB** upgrades within its series.

### Which OS fits this PC

<img src="docs/images/systems-dark.png" width="860" alt="The Systems page in dark mode: Windows and Linux tabs, the best Windows for this PC with its score, and a card per Windows version">

D7M reads the PC first: firmware (UEFI or Legacy BIOS, GPT or MBR), Secure Boot, TPM, CPU and its features (PAE, NX, SSE2, SSE4.2…), memory, disks and graphics.

Results come in two tabs, **Windows** and **Linux**. Each tab opens with the best pick for this PC and why, followed by a card per version:

| Windows | Linux |
|---|---|
| Windows 11 · Windows 11 IoT Enterprise LTSC 2024 · Windows 10 IoT Enterprise LTSC 2021 · Windows 10 · Windows 7 | Ubuntu Desktop LTS · Debian · Fedora Workstation |

Each card has a score, a pass, note or fail line per requirement (for example *TPM 2.0*, *NX turned on*, *kernel new enough for this GPU*) and how long the version gets security updates. Older PCs are spotted on their own: a PC without NX, or with 1 GB of memory, gets pointed to the Windows that still runs on it. Windows 7 is for PCs too old for Windows 10.

**Windows 7 final updates.** Microsoft no longer offers Windows 7 itself, so bring your own disc. D7M can't run on Windows 7, but it can save every update Microsoft released for it to a folder or USB drive:

- Service Pack 1, the April 2016 convenience rollup and the servicing stack updates, through the last monthly rollup of January 2020, as 32-bit or 64-bit
- every file downloaded from the Microsoft Update Catalog and checked against Microsoft's SHA-1
- an `Install-Updates.cmd` script that runs on the Windows 7 PC: it skips what's already installed, installs the rest in order, and restarts between stages, carrying on by itself after each sign-in

Pick what the PC is for (everyday, gaming or development). D7M then shows:

- an official download link (an evaluation for the LTSC editions)
- what to do before installing: USB stick, backup, dual-boot layout, switching to UEFI, turning on TPM or virtualization

### Local web stack

<img src="docs/images/services-dark.png" width="860" alt="The Services page in dark mode: Apache, MariaDB and phpMyAdmin cards with port, uptime and process, start and stop buttons, and config files">

- **Services.** Start, stop and restart Apache and MariaDB, choose whether they start with Windows, and see ports, uptime and port conflicts. phpMyAdmin has its own card: turn its `/phpmyadmin` alias on or off, and edit `config.inc.php`.
- **Live config editor.** Opens `httpd.conf`, `httpd-vhosts.conf`, `php.ini`, `my.ini` and the logs.
  - Apache configs are tested with `httpd -t` before a restart.
  - Edits made by other programs are picked up too.
  - When a change needs a restart, a banner on every page names the service, lists what changed, and has **Restart now**.
- **PHP versions.** `C:\php\current` is a junction to the active version and sits first in the system PATH. Switching versions:
  - repoints the junction
  - rewrites Apache's `LoadModule` line
  - restarts Apache

  Extensions can be turned on or off per version.
- **Local sites.** Create `myapp.test` sites with an Apache virtual host and a `hosts` entry. D7M detects the Laravel/Symfony `public` folder, and can add HTTPS with a locally trusted certificate (mkcert). If Apache rejects a change, it is rolled back.
- **Security and firewall.** One switch per option, each tested before it's kept:

  | Apache | MariaDB |
  |---|---|
  | Block other devices in Windows Firewall | Block other devices in Windows Firewall |
  | Listen on `127.0.0.1` only | `bind-address=127.0.0.1` |
  | Hide versions (`ServerTokens Prod`, no `X-Powered-By`, `expose_php = Off`) | `local_infile=0` |
  | Safe headers (`nosniff`, `SAMEORIGIN`, referrer policy), `TraceEnable Off` | |
  | No folder listings in `htdocs` | |

  Firewall rules leave `localhost` working, because Windows never filters loopback traffic.
- **MariaDB root password.** D7M checks the current password, then changes every `root` account. Neither password appears in a command line or the log.

### Drivers

D7M reads the CPU, GPU and motherboard and offers the official tools:

- NVIDIA App, Intel Driver & Support Assistant, MSI Center and ASUS Armoury Crate.
- On laptops and prebuilt PCs: Dell Command | Update, Lenovo System Update and HP Support Assistant.
- For other makers, the AMD, Gigabyte, ASRock or Acer download page.

It also lists missing drivers from Windows Update and installs them.

### Hands-free mode

One button installs everything:

1. Drivers first (on by default). On a Dell, Lenovo or HP PC, D7M installs the maker's tool and runs it silently. Then it installs every driver Windows Update offers. BIOS and firmware updates are left to you.
2. Then every app, plus optional updates.

Meanwhile D7M keeps the PC awake and restarts it when an installer asks. It continues after you sign in, through a one-time logon task with the queue saved encrypted. At the end it shows a report, which is also saved with the logs.

### Windows tweaks

<img src="docs/images/tweaks-light.png" width="860" alt="The Windows tweaks page: a find box, a button per group, and the groups as cards in two columns with a switch per setting">

39 reversible switches in seven groups. The groups sit side by side as cards, each showing how many of its settings are on. Find a setting by name, or pick a group at the top to see only that one:

| Group | Examples |
|---|---|
| File Explorer | file extensions, hidden files, classic right-click menu, open to This PC, full path in the title bar, no grouping in any folder |
| Taskbar and Start | taskbar on the left, hide search, Task View and widgets, End task, seconds in the clock, no recommendations or web results |
| Look | dark mode, no transparency, accent color on title bars |
| Privacy | no ads and suggestions, no advertising ID, required diagnostic data only, hide Copilot, no Recall snapshots |
| System | clipboard history, Storage Sense, no Fast Startup, no hibernation, no automatic restart for updates, Num Lock at startup |
| Gaming | Game Mode, no background recording, hardware-accelerated GPU scheduling, raw mouse input, no Sticky Keys prompt, High performance plan |
| Development | long paths, Developer Mode, PowerShell scripts (RemoteSigned) |

D7M can also remove preinstalled Microsoft apps.

## Linux

The same app and UI run in a native window (Photino on WebKitGTK). D7M uses the distribution's package manager (**apt, dnf, pacman or zypper**):

| App | Linux source |
|---|---|
| Python + pip, Node.js + npm, Git, Composer | Distribution packages |
| Apache, MariaDB | Distribution packages, enabled and started with systemd |
| PHP | Distribution packages, with the Apache module and common extensions |
| Visual Studio Code, Steam | Flathub (per user) |

- **Password:** steps that need root go through `pkexec`, so your desktop asks for the password once per install.
- **Services:** Apache and MariaDB are controlled with `systemctl`, and Apache is tested with `apachectl -t` before a restart.
- **OS check:** works as on Windows.
- **Windows only:** PHP version switching, local sites, drivers and Windows tweaks.

**Requirements:** x64 or ARM64, with WebKitGTK 4.1, GTK 3 and polkit. That means Ubuntu 22.04+, Debian 12+, Fedora, Arch or openSUSE. `install.sh` installs these and adds D7M to the app menu:

```sh
tar -xzf d7m-services-<version>-linux-x64.tar.gz
cd d7m-services-<version>-linux-x64 && ./install.sh
```

## Languages

<img src="docs/images/apps-arabic.png" width="860" alt="The Apps page in Arabic, laid out right to left">

The UI comes in **English, Arabic, French, Spanish, Turkish and Urdu**, with Arabic and Urdu laid out right to left. One typeface, IBM Plex, draws every language and every number. Pick a language from the title bar.

The French, Spanish, Turkish and Urdu translations are machine translated, so corrections from native speakers are welcome. To add a language, see [`locales/README.md`](src/D7M.Services/ui-src/locales/README.md).

## Command line

| Command | What it does |
|---|---|
| `D7MServices.exe --probe probe.json` | Writes the OS-check facts as JSON (`d7m-services --probe` on Linux) |
| `D7MServices.exe --selftest report.json` | Read-only check of detection, hardware, services, the probe and every download source |
| `D7MServices.exe --selftest report.json --install-test` | Also downloads PHP and Apache to a temp folder and validates D7M's config with `httpd -t` |
| `D7MServices.exe --page systems` | Opens on a page |

## Build from source

**Requirements:** .NET 10 SDK, Node.js 20+ (builds the UI), and Inno Setup 6 (`winget install JRSoftware.InnoSetup`).

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1 -Version 1.0.4
```

`build.ps1` runs the unit tests, then puts the installer, the x64 and ARM64 portable exes, and both Linux tarballs in `dist/`. Options:

- `-LinuxOnly` builds only Linux. The Linux build is cross-published from Windows; on Linux itself, run `dotnet publish src/D7M.Services.Linux -c Release`.
- `-NoLinux` skips Linux.
- `-SkipTests` skips the unit tests.

### Working on the UI

The UI is TypeScript in `src/D7M.Services/ui-src`, bundled by esbuild into `ui/app.js`. Building either app builds it; the first build runs `npm ci`.

```powershell
cd src/D7M.Services/ui-src
npm run watch    # rebuild on save, with source maps
npm run check    # type-check only
```

`node tests/ui/serve.mjs` serves the UI with a mock backend, so you can work on it in a browser.

To try the real window without the admin prompt, build with `dotnet build src/D7M.Services -p:D7MAsInvoker=true`. The UI works, but installs and system changes fail without admin.

## Tests

```powershell
dotnet test --solution D7M.slnx          # unit tests (xUnit)
cd tests/ui; npm ci; npx playwright install chromium webkit; npx playwright test
```

- **Unit tests** cover the code that edits config files (Apache, vhosts, security options, `php.ini`, `my.ini`), the app catalog, and self-update: file choice, the SHA-256 check and the exe swap.
- **UI tests** run every page in every language against the mock backend, in Chromium (as in WebView2) and WebKit (as in WebKitGTK). They fail on:
  - a script error
  - a missing translation or placeholder
  - a character the font can't draw
  - sideways scrolling at the smallest window size
  - an unlabeled control
- **Trim check:** `tests/trim-check.ps1` publishes the Windows exe trimmed and untrimmed, runs `--selftest` with both, and fails if the reports differ.

GitHub Actions runs all three on every push and pull request.

## Project layout

```
src/D7M.Services/         Windows app: Win32 window (Host/) hosting WebView2, bridge, tray
  Core/                   catalog, installers, PHP, services, hardware, OS probe, self-update, self-test
  ui-src/                 the UI in TypeScript; locales/ has one JSON file per language
  ui/                     what the apps serve: index.html, app.css, fonts, icons and the built app.js
src/D7M.Services.Linux/   Linux app: Photino window, apt/dnf/pacman/zypper and Flathub, systemd
src/D7M.Shared/           code both apps share: OS probe model, app catalog (apps.json), update logic
tools/IconGen/            renders the logo into .ico and installer artwork
tests/D7M.Tests/          unit tests for the Windows engine
tests/D7M.Shared.Tests/   unit tests for the shared code (Windows and Linux)
tests/ui/                 Playwright tests for the UI
installer/                Inno Setup script and artwork; linux/ has install.sh and the desktop entry
design/                   brand board and interactive mockup
docs/images/              screenshots for this README
```

## Contributing

Bug reports, translations and pull requests are welcome. See [CONTRIBUTING.md](CONTRIBUTING.md). To report a security problem, follow [SECURITY.md](SECURITY.md) instead of opening an issue.

## License

D7M Services is released under the [MIT License](LICENSE). The bundled fonts and icons keep their own licenses, listed below.

## Credits

- [IBM Plex](https://github.com/IBM/plex) by IBM ([SIL Open Font License 1.1](src/D7M.Services/ui/assets/fonts/OFL.txt))
- [Tabler Icons](https://tabler.io/icons) (MIT)
- [Microsoft Edge WebView2](https://developer.microsoft.com/microsoft-edge/webview2/) on Windows, [Photino](https://www.tryphotino.io/) on Linux
- [esbuild](https://esbuild.github.io/), [xUnit](https://xunit.net/), [Playwright](https://playwright.dev/), [Inno Setup](https://jrsoftware.org/isinfo.php)
