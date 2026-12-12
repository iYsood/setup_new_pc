# D7M Services for Linux

This is the Linux app. It opens a native window with [Photino](https://www.tryphotino.io/) (WebKitGTK 4.1) and serves the same UI as the Windows app, from `../D7M.Services/ui`, embedded at build time. When the app reports `platform: "linux"`, the UI hides the Windows-only pages.

## Files

| File | What it does |
|---|---|
| `Program.cs` | The window, the `app://` scheme for the embedded UI, `--probe` and `--selftest` |
| `LxBridge.cs` | The same `{id, cmd, args}` JSON messages as the Windows bridge |
| `LxApps.cs` | Apps per package manager (apt, dnf, pacman, zypper) and Flathub, plus the install queue |
| `LxServices.cs` | Apache and MariaDB through `systemctl`, which config files the editor may open, `apachectl -t` before restarts |
| `LxProbe.cs` | OS-check facts from `/proc`, `/sys`, `lsblk`, `lspci` and `mokutil` |
| `LxSelfUpdate.cs` | Self-update: downloads the release tarball for this CPU, checks its SHA-256 and swaps the binary |
| `Infra.cs` | Paths (`~/.config/d7m-services`), log, settings, process runner, `pkexec`, distro detection |

The code it shares with Windows lives in `../D7M.Shared`:
- the OS probe model
- the app catalog (`apps.json`)
- the update logic

## Security

- **Root commands** go through `pkexec`, or run directly when D7M was started as root.
- **Package names** are constants in the code.
- **Flathub ids** are validated before they reach a command line.
- **Updates** are refused unless the downloaded file matches the SHA-256 GitHub lists for it.

## Build and run

```sh
dotnet publish -c Release           # one file: bin/Release/net10.0/linux-x64/publish/d7m-services
./d7m-services                      # needs libwebkit2gtk-4.1-0, libgtk-3-0 and polkit
./d7m-services --probe              # print the OS-check facts as JSON
./d7m-services --selftest out.json  # distro, package manager, apps, services and probe
```

From Windows, `build.ps1 -LinuxOnly` cross-publishes the app for x64 and ARM64. It packs each build into `dist/d7m-services-<version>-linux-<arch>.tar.gz`, together with `install.sh` and the desktop entry.
