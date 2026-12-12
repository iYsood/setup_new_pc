# Changelog

Notable changes to D7M Services. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/). Downloads and SHA-256 checksums are on each [release](https://github.com/iYsood/setup_new_pc/releases).

## [Unreleased]

### Added
- **Automatic updates.** D7M checks its releases 20 seconds after it starts and then every 6 hours. It downloads the new version and checks it against GitHub's SHA-256.
  - The update installs when you close D7M, or right away with **Restart and update** in the status bar.
  - An installed copy runs the new setup silently, a portable copy swaps its exe, and Linux swaps its binary.
  - **Settings → Automatic updates** offers *Automatic*, *Notify only* and *Off*.
- `CONTRIBUTING.md`, `SECURITY.md`, issue and pull request templates, and screenshots in the README.

### Changed
- **One typeface, IBM Plex,** for every language, for numbers and for the logo. It replaces Orbitron, Rajdhani, Inter and the separate Arabic font, and also covers the Turkish letters that were missing before.
- Numbers use fixed-width digits, so counters don't change width.

## [1.4.0] - 2026-12-12

### Added
- **Six languages:** English, Arabic, French, Spanish, Turkish and Urdu, with Arabic and Urdu right to left. The language button opens a menu of all of them.
- **An app catalog in Add app:** about 55 apps in 10 categories, with category filters and icons. The same catalog comes from winget on Windows and Flathub on Linux.
- **Light mode for older PCs.** It turns off animations and heavy effects, turns on by itself on weak hardware, and can be set in Settings.
- **ARM64 builds** for Windows and Linux.

### Changed
- **A smaller, faster Windows app.** The exe went from 68 MB to about 15 MB, and a native Win32 window replaces WPF.
- **Built on .NET 10.**
- **UI code** moved to TypeScript, bundled by esbuild.
- **The activity log** stays smooth with thousands of lines.
- **When the window is minimized,** D7M gives back memory.

### Fixed
- Longer text no longer pushes app cards out of the window at small sizes.
- App names such as Notepad++ display correctly inside Arabic text.
- Linux: an app you add now shows as Added.

## [1.3.0] - 2026-12-10

### Added
- **Drivers in hands-free mode** (on by default). On Dell, Lenovo and HP PCs, D7M installs the maker's tool and runs it silently, then installs the Windows Update drivers.
- **Laptop and prebuilt PC tools** on the Drivers page: Dell Command | Update, Lenovo System Update and HP Support Assistant through winget, and Acer's driver page.

### Changed
- The **Hands-free** button is always shown on Windows.
- **Keyboard and screen reader support:** names on buttons and switches, a visible focus ring, and choosing a PHP version from the keyboard.
- D7M follows Windows' **reduce motion** setting.

### Fixed
- The Windows Update check spinner no longer shrinks into a small spinning circle.
- If apps, PHP versions or services fail to load, D7M shows the reason and a **Try again** button instead of an empty page.
- Uptime reads correctly in Arabic.

## [1.2.1] - 2026-12-04

### Added
- **Restart banner.** Any change that needs a service restart shows a banner on every page, naming the service and what changed, with **Restart now**.
- **MariaDB root password change.** D7M checks the current password, then changes every `root` account. Neither password appears in a command line or the log.
- **Security and firewall card** on the Services page, with one switch per option and **Turn all on**.

### Fixed
- Turning on a PHP extension no longer reports that `php.ini` was changed by another program.
- The same fix applies to `httpd.conf` when adding sites or turning phpMyAdmin on or off.

## [1.2.0] - 2026-12-03

### Added
- **OS install check.** D7M reads the PC's CPU, memory, TPM, UEFI, Secure Boot, graphics and disks, and recommends the best Windows and Linux for it.
- **Linux version** (x64) with apt, dnf, pacman, zypper and Flathub, and Apache and MariaDB control.
- **phpMyAdmin card:** turn it on or off, open it, and edit its settings.

### Changed
- The Services and Sites pages update only what changed, instead of redrawing.
- A flat look without gradients, and the logo is now just **D7M**.

### Fixed
- Pulsar's Swift package failing with "None of the packages installed".

### Removed
- Discord from the apps, and the `language-r`, `emmet` and `linter` Pulsar packages.

## [1.1.0] - 2026-11-28

### Added
- **App updates:** *Update available* on each app, and **Update all**. Apache updates in place and rolls back if the new build rejects your config.
- **Hands-free mode:** installs everything, restarts when needed, continues after sign-in, and ends with a report.
- **Add app:** any winget package, with search.
- **Composer** and **phpMyAdmin**.
- **Local sites** (`myapp.test`) with virtual hosts, `hosts` entries and optional trusted HTTPS.
- **Windows tweaks** and removal of preinstalled Microsoft apps.
- **D7M updates** from Settings.

## [1.0.0] - 2026-11-28

First release:
- 13 apps with detection, silent install and live progress.
- PHP 7.0 to latest, side by side.
- Apache and MariaDB control with a live config editor.
- Official driver tools.
- Atom and Pulsar packages.
- English and Arabic, with light and dark themes.

[Unreleased]: https://github.com/iYsood/setup_new_pc/compare/v1.4.0...HEAD
[1.4.0]: https://github.com/iYsood/setup_new_pc/compare/v1.3.0...v1.4.0
[1.3.0]: https://github.com/iYsood/setup_new_pc/compare/v1.2.1...v1.3.0
[1.2.1]: https://github.com/iYsood/setup_new_pc/compare/v1.2.0...v1.2.1
[1.2.0]: https://github.com/iYsood/setup_new_pc/compare/v1.1.0...v1.2.0
[1.1.0]: https://github.com/iYsood/setup_new_pc/compare/v1.0.0...v1.1.0
[1.0.0]: https://github.com/iYsood/setup_new_pc/releases/tag/v1.0.0
