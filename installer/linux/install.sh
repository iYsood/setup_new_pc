#!/bin/sh
# Installs D7M Services for the current user (no root needed) and its runtime libraries (asks for sudo).
# Usage: ./install.sh            (run from the extracted d7m-services-<version>-linux-x64 or -linux-arm64 folder)
#        ./install.sh --uninstall
set -e
HERE="$(cd "$(dirname "$0")" && pwd)"
BIN="$HOME/.local/bin"
APPS="$HOME/.local/share/applications"
ICONS="$HOME/.local/share/icons/hicolor/256x256/apps"

if [ "$1" = "--uninstall" ]; then
  rm -f "$BIN/d7m-services" "$APPS/d7m-services.desktop" "$ICONS/d7m-services.png"
  echo "D7M Services removed. Settings stay in ~/.config/d7m-services."
  exit 0
fi

# WebKitGTK 4.1 + GTK 3 draw the window; polkit (pkexec) asks for your password when an install needs root.
if command -v apt-get >/dev/null 2>&1; then
  sudo apt-get install -y libwebkit2gtk-4.1-0 libgtk-3-0 libnotify4 policykit-1 2>/dev/null || sudo apt-get install -y libwebkit2gtk-4.1-0 libgtk-3-0 libnotify4 pkexec
elif command -v dnf >/dev/null 2>&1; then
  sudo dnf install -y webkit2gtk4.1 gtk3 libnotify polkit
elif command -v pacman >/dev/null 2>&1; then
  sudo pacman -S --needed --noconfirm webkit2gtk-4.1 gtk3 libnotify polkit
elif command -v zypper >/dev/null 2>&1; then
  sudo zypper --non-interactive install libwebkit2gtk-4_1-0 gtk3 libnotify4 polkit
else
  echo "Unknown package manager: install WebKitGTK 4.1, GTK 3 and polkit yourself."
fi

mkdir -p "$BIN" "$APPS" "$ICONS"
install -m 755 "$HERE/d7m-services" "$BIN/d7m-services"
install -m 644 "$HERE/d7m-services.png" "$ICONS/d7m-services.png"
sed "s|^Exec=.*|Exec=$BIN/d7m-services|" "$HERE/d7m-services.desktop" > "$APPS/d7m-services.desktop"
command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database "$APPS" || true
echo "Installed. Open D7M Services from your app menu, or run: $BIN/d7m-services"
