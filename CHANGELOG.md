# Changelog

Notable changes to D7M Services. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/). Downloads and SHA-256 checksums are on each [release](https://github.com/iYsood/setup_new_pc/releases).

## [Unreleased]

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

[Unreleased]: https://github.com/iYsood/setup_new_pc/compare/v1.0.0...HEAD
[1.0.0]: https://github.com/iYsood/setup_new_pc/releases/tag/v1.0.0
