#!/bin/sh
# Build dist/ghost-library.nar. Needs macOS 14+ and the Command Line Tools (Swift 6.2+).
#   ./build.sh          build the NAR
#   ./build.sh --test   run the tests first
set -eu
cd "$(dirname "$0")"

# Pinned to the release whose preferences and SSTP commands this plugin was checked against.
TAG=v0.2.27
COMMIT=f2ffaefa672c461cf71ecd87ba69a509087be5cd
SOURCE=.vendor/utatane
if [ "$(cat .vendor/ready 2>/dev/null || true)" != "$COMMIT" ]; then
    rm -rf .vendor
    mkdir .vendor
    git -c advice.detachedHead=false clone --quiet --depth 1 --branch "$TAG" https://github.com/opera7133/Utatane.git "$SOURCE"
    [ "$(git -C "$SOURCE" rev-parse HEAD)" = "$COMMIT" ] || { echo "Unexpected commit for $TAG" >&2; exit 1; }
    # Command Line Tools lack the macro behind @State in newer SDKs; the property wrapper itself still works.
    UI="$SOURCE/packages/platform-macos/Sources"
    grep -rl '@State ' "$UI" | while read -r file; do sed -i '' 's/@State /@StateWrapper /g' "$file"; done
    printf 'import SwiftUI\n\ntypealias StateWrapper = SwiftUI.State\n' > "$UI/StateWrapper.swift"
    echo "$COMMIT" > .vendor/ready
fi

run_tests() {
    # Command Line Tools do not always find their own Swift Testing macros.
    macros="$(dirname "$(xcrun --find swift)")/../lib/swift/host/plugins/testing"
    swift test -j 4 --scratch-path .build/tests -Xswiftc -plugin-path -Xswiftc "$macros"
}

# The renderer and the app are independent packages; build them side by side.
swift build -c release -j 4 --package-path Renderer & renderer=$!
{ [ "${1:-}" != "--test" ] || run_tests; } && swift build -c release -j 4 --product GhostLibrary && app=0 || app=$?
wait "$renderer"
[ "$app" = 0 ] || exit "$app"
BIN=$(swift build -c release --show-bin-path)
RENDERER_BIN=$(swift build -c release --package-path Renderer --show-bin-path)

STAGE=dist/ghost_library
APP="$STAGE/Ghost Library.app"
rm -rf dist
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources" "$STAGE/LICENSES"
cp Plugin/descript.txt Plugin/install.txt "$STAGE/"
cp Plugin/Info.plist "$APP/Contents/"
/usr/libexec/PlistBuddy -c "Set :CFBundleShortVersionString $(cat ../VERSION)" "$APP/Contents/Info.plist"
cp Plugin/AppIcon.icns "$APP/Contents/Resources/"
cp "$BIN/GhostLibrary" "$RENDERER_BIN/GhostPreviewRenderer" "$APP/Contents/MacOS/"
cp ../LICENSE "$STAGE/LICENSES/ghost-library-MIT.txt"
cp "$SOURCE/LICENSE" "$STAGE/LICENSES/utatane-MIT.txt"
cp Renderer/.build/checkouts/ZIPFoundation/LICENSE "$STAGE/LICENSES/ZIPFoundation-MIT.txt"
strip -x "$APP/Contents/MacOS/"*
clang -Os -Wall -Wextra -Werror -fvisibility=hidden -mmacosx-version-min=14.0 -dynamiclib \
    -install_name @rpath/libghostlibrary.dylib -o "$STAGE/libghostlibrary.dylib" Plugin/plugin.c

# Ad-hoc signatures: enough for a copy built on this Mac.
codesign --force --sign - "$STAGE/libghostlibrary.dylib"
codesign --force --sign - "$APP/Contents/MacOS/GhostPreviewRenderer"
codesign --force --sign - "$APP"
codesign --verify --strict "$APP"

(cd "$STAGE" && zip -qry ../ghost-library.nar .)
echo "dist/ghost-library.nar"
