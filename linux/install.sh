#!/bin/sh
# Anime Games Launcher - Linux installer (x86_64)
#
# Installs the self-contained application, a menu entry and the icon.
# The default is a per-user install: no root needed, and it also works on
# immutable distributions such as Bazzite / Silverblue.

set -eu

APP_ID="anime-games-launcher"
APP_NAME="Anime Games Launcher"

MODE="user"
PREFIX=""
UNINSTALL=0

usage() {
    cat <<EOF
Usage: ./install.sh [options]

Options:
  --user          Install for the current user only (default).
                    App files : ~/.local/opt/$APP_ID
                    Command   : ~/.local/bin/$APP_ID
                    Menu/icon : ~/.local/share/...
  --system        Install for all users (needs root).
                    App files : /opt/$APP_ID
                    Command   : /usr/bin/$APP_ID
                    Menu/icon : /usr/share/...
  --prefix DIR    Custom directory for the application files.
  --uninstall     Remove the installation (settings are kept).
  -h, --help      Show this help.

Examples:
  ./install.sh                    install for the current user
  ./install.sh --uninstall        remove the per-user installation
  sudo ./install.sh --system      install system-wide (Arch, CachyOS, ...)
EOF
}

while [ $# -gt 0 ]; do
    case "$1" in
        --user) MODE="user" ;;
        --system) MODE="system" ;;
        --prefix)
            [ $# -ge 2 ] || { echo "install.sh: --prefix needs a directory" >&2; exit 2; }
            PREFIX="$2"
            shift
            ;;
        --uninstall) UNINSTALL=1 ;;
        -h|--help) usage; exit 0 ;;
        *) echo "install.sh: unknown option: $1" >&2; usage >&2; exit 2 ;;
    esac
    shift
done

if [ "$MODE" = "system" ]; then
    : "${PREFIX:=/opt/$APP_ID}"
    DATA_DIR="/usr/share"
    BIN_DIR="/usr/bin"
    if [ "$(id -u)" -ne 0 ]; then
        echo "install.sh: --system needs root; run: sudo ./install.sh --system" >&2
        exit 1
    fi
else
    : "${PREFIX:=$HOME/.local/opt/$APP_ID}"
    DATA_DIR="${XDG_DATA_HOME:-$HOME/.local/share}"
    BIN_DIR="$HOME/.local/bin"
fi

PREFIX="${PREFIX%/}"
BIN_PATH="$PREFIX/$APP_ID"
DESKTOP_DIR="$DATA_DIR/applications"
DESKTOP_FILE="$DESKTOP_DIR/$APP_ID.desktop"
ICON_DIR="$DATA_DIR/icons/hicolor/256x256/apps"
ICON_FILE="$ICON_DIR/$APP_ID.png"
LINK="$BIN_DIR/$APP_ID"

# Quote a value for the Exec= key of a desktop entry when it has spaces or
# other reserved characters (Desktop Entry Specification, "The Exec key").
desktop_quote() {
    case "$1" in
        *[!A-Za-z0-9_./+-]*) printf '"%s"' "$1" ;;
        *) printf '%s' "$1" ;;
    esac
}

refresh_caches() {
    if command -v update-desktop-database >/dev/null 2>&1; then
        update-desktop-database "$DESKTOP_DIR" >/dev/null 2>&1 || true
    fi
    if [ "$DATA_DIR" = "/usr/share" ] || [ -f "$DATA_DIR/icons/hicolor/index.theme" ]; then
        if command -v gtk-update-icon-cache >/dev/null 2>&1; then
            gtk-update-icon-cache -q -t "$DATA_DIR/icons/hicolor" >/dev/null 2>&1 || true
        fi
    fi
}

if [ "$UNINSTALL" -eq 1 ]; then
    rm -f "$BIN_PATH" "$DESKTOP_FILE" "$ICON_FILE" "$LINK"
    rmdir "$PREFIX" 2>/dev/null || true
    if [ "$MODE" = "system" ]; then
        rm -f "$DATA_DIR/licenses/$APP_ID/LICENSE"
        rmdir "$DATA_DIR/licenses/$APP_ID" 2>/dev/null || true
    fi
    refresh_caches
    echo "$APP_NAME removed from $PREFIX"
    echo "Settings were kept in ${XDG_CONFIG_HOME:-$HOME/.config}/AnimeGamesLauncher"
    exit 0
fi

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
for f in "$APP_ID" "$APP_ID.png"; do
    if [ ! -f "$SCRIPT_DIR/$f" ]; then
        echo "install.sh: missing file next to the script: $f" >&2
        echo "Extract the whole archive (AnimeGamesLauncher-Linux-*-x86_64.tar.gz) and run install.sh from inside it." >&2
        exit 1
    fi
done

mkdir -p "$PREFIX" "$DESKTOP_DIR" "$ICON_DIR" "$BIN_DIR"

# Remove the old binary first: overwriting a running executable fails with
# "Text file busy" (ETXTBSY) on Linux.
rm -f "$BIN_PATH"
cp "$SCRIPT_DIR/$APP_ID" "$BIN_PATH"
chmod 755 "$BIN_PATH"
cp "$SCRIPT_DIR/$APP_ID.png" "$ICON_FILE"
chmod 644 "$ICON_FILE"
ln -sf "$BIN_PATH" "$LINK"

EXEC_LINE=$(desktop_quote "$BIN_PATH")
cat > "$DESKTOP_FILE" <<EOF
[Desktop Entry]
Type=Application
Version=1.0
Name=$APP_NAME
Name[ms]=$APP_NAME
GenericName=Anime Game Library Manager
GenericName[ms]=Pengurus Pustaka Game Anime
Comment=Manage, launch and safely move 8 anime games between drives
Comment[ms]=Urus, lancar dan pindah 8 game anime antara drive dengan selamat
Exec=$EXEC_LINE
Icon=$APP_ID
Terminal=false
Categories=Game;Utility;
Keywords=anime;game;launcher;genshin;honkai;wuthering;endfield;mover;
StartupNotify=true
StartupWMClass=$APP_ID
EOF
chmod 644 "$DESKTOP_FILE"

if [ "$MODE" = "system" ] && [ -f "$SCRIPT_DIR/LICENSE" ]; then
    mkdir -p "$DATA_DIR/licenses/$APP_ID"
    cp "$SCRIPT_DIR/LICENSE" "$DATA_DIR/licenses/$APP_ID/LICENSE"
fi

refresh_caches

echo "$APP_NAME installed"
echo "  Application : $BIN_PATH"
echo "  Command     : $LINK"
echo "  Menu entry  : $DESKTOP_FILE"
echo "  Icon        : $ICON_FILE"
case ":$PATH:" in
    *":$BIN_DIR:"*) ;;
    *) echo "Note: $BIN_DIR is not in your PATH; run $BIN_PATH or use the menu entry." ;;
esac
echo "Start it from your applications menu or by running: $APP_ID"
