# Changelog

Notable changes to D7M Services. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/). Downloads and SHA-256 checksums are on each [release](https://github.com/iYsood/setup_new_pc/releases).

## [Unreleased]

## [1.0.4] - 2026-12-17

### Added
- **Windows tweaks:** "No grouping in folders" sets Group by to None in every folder, including Downloads, which Windows groups by date. Icon sizes, sorting and columns stay as they are, and turning it off brings the old grouping back.

## [1.0.3] - 2026-12-17

### Changed
- **Languages:** error messages, install steps, startup lines, the tray menu and folder pickers now follow the language you picked; they were always in English. All the text of a language is in one file, `ui-src/locales/<language>.json`.
- **Arabic:** text no longer uses tanween marks ("جاري التحميل" instead of "جارٍ التحميل").

### Fixed
- **PHP:** `mysqli` was turned on twice in `php.ini`, so PHP printed `Module "mysqli" is already loaded` on every run. D7M now turns each extension on once, and repairs the `php.ini` of installed PHP versions when it starts.

## [1.0.2] - 2026-12-12

### Added
- **Update check at startup:** each time D7M opens it looks for a new version and, if there is one, shows what's new with **Update now** or **Skip for now** (it asks again at the next start). Off when automatic updates are turned off, and quiet while D7M carries on after a restart.

### Changed
- **Windows tweaks** are laid out in two balanced columns of cards, one per group, with category buttons (All, File Explorer, Taskbar and Start…) to show one group at a time. Each card shows how many of its settings are on.

## [1.0.1] - 2026-12-12

### Added
- **Windows 7 final updates:** D7M saves every update Microsoft released for Windows 7 (SP1 through the January 2020 rollup, 32-bit or 64-bit) to a folder or USB drive, checked against Microsoft's SHA-1, with a script that installs them in order on the Windows 7 PC and restarts between stages.

### Changed
- **Which OS fits this PC** now has a Windows tab and a Linux tab, each with its best pick and a card per version.
  - Windows: 11, 11 IoT Enterprise LTSC 2024, 10 IoT Enterprise LTSC 2021, 10 and 7, with each version's support end date.
  - Linux: Ubuntu, Debian and Fedora.
  - Reads the CPU's PAE, NX, SSE2, CX16, LAHF, SSE4.2 and POPCNT support, so PCs too old for Windows 10 get Windows 7.
  - The "Older PC" filter is gone: older hardware is detected on its own.
  - Windows 10 now shows Extended Security Updates until 12 October 2027.
- **Windows tweaks:** 38 settings in 7 groups (File Explorer, taskbar and Start, look, privacy, system, gaming, development), with a find box. New ones include turning off widgets, ads and suggestions, Copilot, Recall and Fast Startup; clipboard history; Num Lock at startup; and allowing PowerShell scripts.
- Minimize, maximize and close fill the whole title bar height, so the hover color covers the full button.

### Removed
- Pulsar from the app list (Windows and Linux). Atom keeps its language packages.

## [1.0.0] - 2026-12-12

First public release.

### Apps
- **Silent installs with live progress**, from each vendor's official source:
  - All-in-One Runtimes
  - Python + pip, Node.js + npm, Git
  - MariaDB + HeidiSQL, Apache Lounge, PHP 7.0 to latest
  - Composer, phpMyAdmin
  - Atom and Pulsar with language packages
  - Visual Studio Community, Microsoft 365 Apps, Steam
- **Detection** of what's already installed, **Update available** on each app, and **Update all**. Apache keeps your config and rolls back if the new build rejects it.
- **Add app:** about 55 more apps in 10 categories, from winget on Windows and Flathub on Linux, plus any other winget package.
- **Hands-free mode:** drivers first (Dell, Lenovo and HP tools, then Windows Update), then every app. It restarts when an installer needs it, continues after sign-in, and ends with a report.

### Local web stack
- **Services:** start, stop and restart Apache and MariaDB, with ports, uptime and conflicts, and a tray icon.
- **Live config editor:** tests Apache with `httpd -t` before a restart. A restart banner shows whenever a change needs one.
- **PHP versions** side by side, with a one-click switch and extensions per version.
- **Local `.test` sites** with virtual hosts, `hosts` entries and optional trusted HTTPS (mkcert).
- **Security and firewall switches** for Apache and MariaDB, and a MariaDB root password change.

### PC setup
- **Which OS fits this PC:**
  - reads firmware, Secure Boot, TPM, CPU, memory, disks and graphics
  - scores Windows 11, Windows 10, Ubuntu, Linux Mint, Fedora, Pop!_OS and Xubuntu
  - gives an official download and the steps to take first
- **Drivers:** the official tools for your CPU, GPU and motherboard, and missing drivers from Windows Update.
- **Windows tweaks:** reversible switches, and removal of preinstalled Microsoft apps.

### The app
- **Windows:** one self-contained exe of about 15 MB (.NET 10, a native Win32 window hosting WebView2), for x64 and ARM64.
- **Linux:** x64 and ARM64, using apt, dnf, pacman, zypper and Flathub.
- **Six languages:** English, Arabic, French, Spanish, Turkish and Urdu, with right-to-left layout for Arabic and Urdu. One typeface, IBM Plex, draws all of them and every number.
- **Looks:** light and dark themes, and a light mode that turns itself on for older PCs.
- **Automatic updates** from GitHub releases. Every download is checked against GitHub's SHA-256, and the update installs when you close the app. You can choose *Automatic*, *Notify only* or *Off*.

[Unreleased]: https://github.com/iYsood/setup_new_pc/compare/v1.0.4...HEAD
[1.0.4]: https://github.com/iYsood/setup_new_pc/releases/tag/v1.0.4
[1.0.3]: https://github.com/iYsood/setup_new_pc/releases/tag/v1.0.3
[1.0.2]: https://github.com/iYsood/setup_new_pc/releases/tag/v1.0.2
[1.0.1]: https://github.com/iYsood/setup_new_pc/releases/tag/v1.0.1
[1.0.0]: https://github.com/iYsood/setup_new_pc/releases/tag/v1.0.0
