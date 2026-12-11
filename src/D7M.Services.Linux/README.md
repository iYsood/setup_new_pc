# D7M Services for Linux

The Linux host for D7M Services. It opens a native window with [Photino](https://www.tryphotino.io/) (WebKitGTK 4.1) and serves the same UI as the Windows app (`../D7M.Services/ui`, embedded at build time). The UI hides Windows-only pages when the host reports `platform: "linux"`.

| File | What it does |
|---|---|
| `Program.cs` | Window, `app://` scheme for the embedded UI, `--probe` and `--selftest` |
| `LxBridge.cs` | The same `{id, cmd, args}` JSON protocol as the Windows bridge |
| `LxApps.cs` | App catalog per package manager (apt, dnf, pacman, zypper) and Flathub, plus the install queue |
| `LxServices.cs` | Apache and MariaDB through `systemctl`, config editor allow-list, `apachectl -t` before restarts |
| `LxProbe.cs` | OS-check facts from `/proc`, `/sys`, `lsblk`, `lspci`, `mokutil` |
| `Infra.cs` | Paths (`~/.config/d7m-services`), log, settings, process runner, `pkexec`, distro detection |

Root commands go through `pkexec` (or run directly when started as root). Package names are constants and Flathub ids are validated before they reach a shell.

## Build and run

```sh
dotnet publish -c Release           # single file: bin/Release/net10.0/linux-x64/publish/d7m-services
./d7m-services                      # needs libwebkit2gtk-4.1-0, libgtk-3-0, polkit
./d7m-services --probe              # print the OS-check facts as JSON
./d7m-services --selftest out.json  # distro, package manager, apps, services, probe
```

From Windows, `build.ps1 -LinuxOnly` cross-publishes it and packs `dist/d7m-services-<version>-linux-x64.tar.gz` with `install.sh` and the desktop entry.
