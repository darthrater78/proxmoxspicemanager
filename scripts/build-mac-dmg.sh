#!/usr/bin/env bash
# Builds dist/Proxmox-SPICE-Manager.dmg: the Mac app ready-made, to drag into Applications.
# Needs the installer that build-mac.sh makes, and runs that very file to put the app together,
# so both ways to install give the same app.
#   bash scripts/build-mac-dmg.sh               # --app FOLDER only makes the app, in FOLDER
# There is no Apple developer certificate, so the app is signed "ad hoc": macOS blocks its first
# opening until the user allows it in System Settings (see the README).
set -euo pipefail
cd "$(dirname "$0")/.."

name="Proxmox SPICE Manager"
installer=dist/setup-proxmox-spice-manager-macos.sh
out=dist/Proxmox-SPICE-Manager.dmg
die() { echo "build-mac-dmg.sh: $*" >&2; exit 1; }
[ -f "$installer" ] || die "no $installer; run build-mac.sh first"

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# Into a home folder of its own, not this user's Applications
mkdir "$work/home"
HOME="$work/home" bash "$installer" >/dev/null
app="$work/home/Applications/$name.app"
contents="$app/Contents"
lib="$contents/lib/python3.13"

# Tools for developers. pip's scripts also hold the path of this build.
rm -rf "${contents:?}/bin" "$contents/lib/pkgconfig" "$contents"/lib/*.in "$lib"/config-* \
  "$lib/ensurepip" "$lib/idlelib" "$lib/turtledemo" "$lib/site-packages/pip" "$lib"/site-packages/pip-*.dist-info
sed -i '' '/bin\//d' "$lib"/site-packages/*.dist-info/RECORD
cp LICENSE "$contents/Resources/LICENSE.txt"
cp -R macos/licenses "$contents/Resources/Licenses"
chmod -R u+rwX,go=rX "$app"   # for every user of the Mac it is copied to
if grep -rlF "$(basename "$work")" "$app"; then die "these files hold the path of this build"; fi

# Only the app around it is signed here. Python keeps the signature it came with: the Keychain
# knows the app by that, so saved secrets stay readable after an update.
codesign --force --sign - --timestamp=none --identifier io.github.darthrater78.proxmox-spice-manager "$app"
codesign --verify --deep --strict "$app"

if [ "${1:-}" = --app ]; then
  ditto "$app" "${2:?usage: build-mac-dmg.sh [--app FOLDER]}/$name.app"
  exit 0
fi

mkdir "$work/disk"
mv "$app" "$work/disk/"
ln -s /Applications "$work/disk/Applications"
cp macos/first-opening.txt "$work/disk/How to open it the first time.txt"
rm -f "$out"
hdiutil create -quiet -volname "$name" -srcfolder "$work/disk" -fs HFS+ -format ULMO "$out"
hdiutil verify -quiet "$out"
echo "Built $out, version $(bash scripts/version.sh)"
