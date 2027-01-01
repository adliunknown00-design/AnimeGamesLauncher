# Anime Games Launcher for Linux - build the release archive.
#
# Usage:  ./build-release.sh [version]
# Output: dist-linux/AnimeGamesLauncher-Linux-<version>-x86_64.tar.gz
#
# Requirements: .NET 8 SDK (`dotnet`) on PATH, or DOTNET=/path/to/dotnet.
# Run with bash (Linux, macOS, WSL or Git Bash on Windows).

set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
REPO_DIR=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)

DOTNET="${DOTNET:-dotnet}"
command -v "$DOTNET" >/dev/null 2>&1 || {
    echo "build-release.sh: .NET 8 SDK not found. Set DOTNET=/path/to/dotnet" >&2
    exit 1
}

PROJECT="$SCRIPT_DIR/src/AnimeGamesLauncher.Linux/AnimeGamesLauncher.Linux.csproj"
VERSION="${1:-}"
if [ -z "$VERSION" ]; then
    VERSION=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$PROJECT" | head -n 1)
fi
if [ -z "$VERSION" ]; then
    echo "build-release.sh: could not read <Version> from $PROJECT" >&2
    exit 1
fi

APP_ID="anime-games-launcher"
NAME="$APP_ID-$VERSION"
OUT_DIR="$REPO_DIR/dist-linux"
STAGE_ROOT="$OUT_DIR/stage"
STAGE="$STAGE_ROOT/$NAME"
PUBLISH_DIR="$OUT_DIR/publish"
ARCHIVE="$OUT_DIR/AnimeGamesLauncher-Linux-$VERSION-x86_64.tar.gz"

echo "==> Publishing Anime Games Launcher $VERSION for linux-x64 (self-contained, single file)"
rm -rf "$PUBLISH_DIR" "$STAGE_ROOT"
mkdir -p "$PUBLISH_DIR" "$STAGE"

"$DOTNET" publish "$PROJECT" \
    -c Release \
    -r linux-x64 \
    --self-contained true \
    -p:PublishSingleFile=true \
    -p:IncludeNativeLibrariesForSelfExtract=true \
    -p:EnableCompressionInSingleFile=true \
    -p:DebugType=none \
    -p:DebugSymbols=false \
    -o "$PUBLISH_DIR"

if [ ! -f "$PUBLISH_DIR/AnimeGamesLauncher.Linux" ]; then
    echo "build-release.sh: publish output not found in $PUBLISH_DIR" >&2
    exit 1
fi

echo "==> Staging $STAGE"
cp "$PUBLISH_DIR/AnimeGamesLauncher.Linux" "$STAGE/$APP_ID"
chmod 755 "$STAGE/$APP_ID"
cp "$SCRIPT_DIR/install.sh" "$STAGE/install.sh"
chmod 755 "$STAGE/install.sh"
cp "$SCRIPT_DIR/packaging/anime-games-launcher.desktop" "$STAGE/$APP_ID.desktop"
cp "$SCRIPT_DIR/packaging/$APP_ID.png" "$STAGE/$APP_ID.png"
cp "$REPO_DIR/LICENSE" "$STAGE/LICENSE"
# Keep Unix line endings even when the script is run on Windows.
sed -i 's/\r$//' "$STAGE/install.sh" "$STAGE/$APP_ID.desktop"

echo "==> Creating $ARCHIVE"
tar -C "$STAGE_ROOT" --owner=0 --group=0 --numeric-owner -czf "$ARCHIVE" "$NAME"

echo "==> SHA-256"
if command -v sha256sum >/dev/null 2>&1; then
    (cd "$OUT_DIR" && sha256sum "$(basename "$ARCHIVE")")
else
    (cd "$OUT_DIR" && shasum -a 256 "$(basename "$ARCHIVE")")
fi
echo "Done: $ARCHIVE"
