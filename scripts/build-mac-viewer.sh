#!/bin/bash
# Builds dist/mac-viewer.tar.gz: Proxmox SPICE Viewer, the app that shows consoles on a Mac.
# It is Spice Client (https://github.com/nlink-jp/spice-client, MIT) at a fixed commit plus
# macos/viewer/spice-client.patch. Needs a Mac with Apple silicon and Apple's Command Line Tools
# with a macOS 26 SDK; not Xcode.
#   bash scripts/build-mac-viewer.sh          # --test also runs the tests of the viewer and of its SPICE library
set -euo pipefail
cd "$(dirname "$0")/.."
root="$PWD"

COMMIT=c1bc6616099889e210c106bc20d14a55e596d458   # tag v0.3.0
RELEASE_URL="https://github.com/nlink-jp/spice-client/releases/download/v0.3.0/spice-client-v0.3.0-darwin-arm64.zip"
RELEASE_SHA256=f313e41f2bbffde1466f50553203da2739b1cd6894ef061f9e5a2210de5d8aa6
NAME="Proxmox SPICE Viewer"
BUNDLE_ID="io.github.darthrater78.proxmox-spice-viewer"

die() { echo "build-mac-viewer.sh: $*" >&2; exit 1; }
if [ "$(uname -s)" != Darwin ] || [ "$(uname -m)" != arm64 ]; then die "this needs a Mac with Apple silicon"; fi
# The macOS 27 SDK's SwiftUI needs Xcode to compile, so the newest 26 one is used
sdk="${MAC_SDK:-}"
if [ -z "$sdk" ]; then
  for found in "$(xcode-select -p)"/SDKs/MacOSX26*.sdk "$(xcode-select -p)"/Platforms/MacOSX.platform/Developer/SDKs/MacOSX26*.sdk; do
    if [ -d "$found" ]; then sdk="$found"; fi
  done
fi
[ -d "$sdk" ] || die "no macOS 26 SDK found; set MAC_SDK to one"
version="$(bash scripts/version.sh)"

work="$root/dist/viewer-build"
src="$work/src"
mkdir -p "$src"
cd "$src"
[ -d .git ] || git init -q .
git cat-file -e "$COMMIT^{commit}" 2>/dev/null || git fetch -q --depth 1 https://github.com/nlink-jp/spice-client.git "$COMMIT"
git checkout -q --force --detach "$COMMIT"
git clean -qfd
git apply --whitespace=nowarn "$root/macos/viewer/spice-client.patch"

# Compiling the shaders needs Xcode, so they come compiled from the official release of this commit
zip="$work/release.zip"
[ "$(shasum -a 256 "$zip" 2>/dev/null | awk '{print $1}')" = "$RELEASE_SHA256" ] \
  || curl -fsSL --proto '=https' --tlsv1.2 --max-time 300 -o "$zip" "$RELEASE_URL"
[ "$(shasum -a 256 "$zip" | awk '{print $1}')" = "$RELEASE_SHA256" ] || die "the Spice Client release doesn't match its checksum"
prebuilt=Vendor/SwiftSpice/Plugins/CompileMetalShaders/Prebuilt
mkdir -p "$prebuilt"
for bundle in SwiftSpice_SwiftSpice SwiftSpice_SpiceMetalCompositor; do
  unzip -p "$zip" "Spice Client.app/Contents/Resources/$bundle.bundle/Contents/Resources/SpiceVideoCompositor.metallib" > "$prebuilt/$bundle.metallib"
done

export SDKROOT="$sdk"
build=(--disable-sandbox -c release --scratch-path "$work/build" --sdk "$sdk")
swift build "${build[@]}"
if [ "${1:-}" = --test ]; then
  swift test --disable-sandbox --scratch-path "$work/test" --sdk "$sdk"
  # The library is a package of its own, so the line above leaves its tests out. These two read and draw the pictures.
  swift test --disable-sandbox --package-path Vendor/SwiftSpice --scratch-path "$work/test-library" --sdk "$sdk" \
    --filter 'SpiceCodecsTests|SpiceCoreTests'
fi
bin="$(swift build "${build[@]}" --show-bin-path)"

app="$work/$NAME.app"
rm -rf "$app"
res="$app/Contents/Resources"
mkdir -p "$app/Contents/MacOS" "$res/Licenses"
cp "$bin/SpiceClient" "$app/Contents/MacOS/SpiceClient"
plist="$app/Contents/Info.plist"
cp Resources/Info.plist "$plist"
for key in CFBundleName CFBundleDisplayName; do plutil -replace "$key" -string "$NAME" "$plist"; done
for key in CFBundleShortVersionString CFBundleVersion; do plutil -replace "$key" -string "$version" "$plist"; done
plutil -replace CFBundleIdentifier -string "$BUNDLE_ID" "$plist"
plutil -replace NSHumanReadableCopyright -string "© 2026 nlink-jp. Spice Client, changed for Proxmox SPICE Manager; based on Maspice and SwiftSpice. See the bundled notices." "$plist"
plutil -replace NSLocalNetworkUsageDescription -string "$NAME connects to virtual machines, and the Proxmox servers in front of them, on your local network." "$plist"
plutil -lint -s "$plist"
for bundle in SwiftSpice_SwiftSpice SwiftSpice_SpiceMetalCompositor; do ditto "$bin/$bundle.bundle" "$res/$bundle.bundle"; done
cp LICENSE NOTICE.md "$res/"
cp Vendor/UPSTREAM.json Vendor/SwiftSpice/THIRD_PARTY_NOTICES.md Vendor/SwiftSpice/Artifacts/NATIVE_DEPENDENCIES.md "$res/Licenses/"
cp Vendor/SwiftSpice/LICENSE "$res/Licenses/SwiftSpice-MIT.txt"
(cd Vendor/SwiftSpice/Artifacts && find . -path '*/Licenses/*' -type f -print0 | cpio -0pdm --quiet "$res/Licenses")
sips -s format icns "$root/icon.png" --out "$res/AppIcon.icns" >/dev/null

# Signed for this Mac only ("ad hoc"): Apple silicon runs nothing unsigned
codesign --force --deep --sign - --options runtime --timestamp=none "$app"
codesign --verify --deep --strict "$app"
[ "$("$app/Contents/MacOS/SpiceClient" --version)" = "$NAME $version" ] || die "the built viewer names another version"
"$app/Contents/MacOS/SpiceClient" --resource-check

COPYFILE_DISABLE=1 tar -czf "$root/dist/mac-viewer.tar.gz" -C "$work" "$NAME.app"
echo "Built dist/mac-viewer.tar.gz, $NAME $version"
