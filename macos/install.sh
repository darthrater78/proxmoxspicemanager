#!/bin/bash
# Installs or updates Proxmox SPICE Manager for the current user, as one app in ~/Applications.
# No admin rights, no Homebrew, no Python needed. Run it in Terminal as yourself:
#   bash setup-proxmox-spice-manager-macos.sh
# The viewer that shows the consoles is inside the app.
# To uninstall, drag the app to the Trash. Settings stay in ~/.config/proxmox-spice.
#
# The app is put together here, on this Mac, instead of being downloaded ready-made. That is why
# macOS opens it without an "unidentified developer" warning.
# Built by scripts/build-mac.sh; the app's files are below the __PAYLOAD__ line.
# Written for macOS's own bash 3.2 and BSD tools.
set -euo pipefail

VERSION="@@VERSION@@"
PY_BUILD="3.13.18+20261215"
PY_URL="https://github.com/astral-sh/python-build-standalone/releases/download/20261215/cpython-3.13.18%2B20261215-aarch64-apple-darwin-install_only_stripped.tar.gz"
PY_SHA256="d48c41b0e03bb060c3a87e18b00e4b1947671fb0286fa6c9066e1637f40c82c8"
APP_NAME="Proxmox SPICE Manager"
BUNDLE_ID="io.github.darthrater78.proxmox-spice-manager"
FOLDER="$HOME/Applications"
APP="$FOLDER/$APP_NAME.app"

die() { echo "Error: $*" >&2; exit 1; }
bundle_id() { /usr/bin/plutil -extract CFBundleIdentifier raw "$1/Contents/Info.plist" 2>/dev/null || true; }

if [ "$(uname -s)" != Darwin ] || [ "$(uname -m)" != arm64 ]; then die "This app is for Macs with Apple silicon."; fi
[ "$(id -u)" -ne 0 ] || die "Run it as yourself, not with sudo: the app goes in your own Applications folder."
[ "$(sw_vers -productVersion | cut -d. -f1)" -ge 26 ] || die "The viewer that shows the consoles needs macOS 26 or newer."
if [ -e "$APP" ] || [ -L "$APP" ]; then
  if [ -L "$APP" ] || [ "$(bundle_id "$APP")" != "$BUNDLE_ID" ]; then
    die "There is already something else named $APP_NAME in $FOLDER. Move it away, then try again."
  fi
fi
case "$(ps -axo command=)" in
  *"$APP/Contents/MacOS/python"*) die "$APP_NAME is open. Quit it, then try again." ;;
  *"$APP/Contents/Helpers/"*) die "A console is open. Close it, then try again." ;;
esac
if [ "$(bundle_id "/Applications/$APP_NAME.app")" = "$BUNDLE_ID" ]; then
  die "$APP_NAME is already in /Applications, from the .dmg file. Update it with a new .dmg, or drag it to the Trash and try again."
fi

umask 077
mkdir -p "$FOLDER"
tmp="$(mktemp -d "$FOLDER/.proxmox-spice-manager.XXXXXX")"   # same disk, so the last step is a rename
trap 'rm -rf "$tmp"' EXIT
new="$tmp/$APP_NAME.app/Contents"
mkdir -p "$new/MacOS" "$new/Resources"

echo "Installing $APP_NAME $VERSION in $FOLDER"
echo "Downloading its private Python ($PY_BUILD)..."
curl -fsSL --proto '=https' --tlsv1.2 --max-time 600 -o "$tmp/python.tar.gz" "$PY_URL" || die "Couldn't download Python. Nothing was changed."
got="$(shasum -a 256 "$tmp/python.tar.gz" | awk '{print $1}')"
[ "$got" = "$PY_SHA256" ] || die "The Python download doesn't match its checksum (expected $PY_SHA256, got $got). Nothing was changed."
tar -xzf "$tmp/python.tar.gz" -C "$tmp"
# Inside the app, so macOS shows the app's own name and icon instead of Python's
mv "$tmp/python/lib" "$new/lib"
mv "$tmp/python/bin/python3.13" "$new/MacOS/python"
py="$new/MacOS/python"

sed -n '/^__PAYLOAD__$/,$p' "$0" | sed '1d' | "$py" -I -c '
import base64, io, sys, tarfile
with tarfile.open(fileobj=io.BytesIO(base64.b64decode(sys.stdin.buffer.read())), mode="r:gz") as t:
    t.extractall(sys.argv[1], filter="data")
' "$new/Resources/app" || die "Couldn't unpack the app. Download the installer again. Nothing was changed."

mkdir "$new/Helpers"
tar -xzf "$new/Resources/app/mac-viewer.tar.gz" -C "$new/Helpers" || die "Couldn't unpack the viewer. Nothing was changed."
rm "$new/Resources/app/mac-viewer.tar.gz"
codesign --verify --deep --strict "$new/Helpers/Proxmox SPICE Viewer.app" || die "The viewer is damaged. Download the installer again. Nothing was changed."

echo "Installing Keychain support..."
"$py" -I -m pip install --quiet --disable-pip-version-check --no-input --no-cache-dir --no-compile --no-warn-script-location --require-hashes \
  --only-binary=:all: --no-deps -r "$new/Resources/app/requirements.txt" \
  || die "Couldn't install Keychain support (it comes from pypi.org). Nothing was changed."

sips -s format icns "$new/Resources/app/icon.png" --out "$new/Resources/app.icns" >/dev/null || die "Couldn't make the app's icon."
cat > "$new/MacOS/launch" <<'L'
#!/bin/sh
here="$(cd "$(dirname "$0")" && pwd)" || exit 1
exec "$here/python" -I -B "$here/../Resources/app/proxmox-spice-manager.py" "$@"
L
chmod 755 "$new/MacOS/launch"
cat > "$new/Info.plist" <<P
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleName</key><string>$APP_NAME</string>
<key>CFBundleDisplayName</key><string>$APP_NAME</string>
<key>CFBundleIdentifier</key><string>$BUNDLE_ID</string>
<key>CFBundleExecutable</key><string>launch</string>
<key>CFBundleIconFile</key><string>app</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleShortVersionString</key><string>$VERSION</string>
<key>LSMinimumSystemVersion</key><string>26.0</string>
<key>LSArchitecturePriority</key><array><string>arm64</string></array>
<key>LSRequiresNativeExecution</key><true/>
<key>NSHighResolutionCapable</key><true/>
</dict></plist>
P
plutil -lint "$new/Info.plist" >/dev/null || die "Couldn't describe the app to macOS. Nothing was changed."
# Python's compiled files are made now, and never later (-B above): changing a signed app breaks its signature
"$py" -I -m compileall -q -f -s "$new" --invalidation-mode unchecked-hash "$new/lib/python3.13" || die "Couldn't prepare Python. Nothing was changed."
# It must start before it replaces a version that works
"$py" -I -c 'import keyring, ssl, tkinter' || die "The new app doesn't start on this Mac. Nothing was changed."

if [ -e "$APP" ]; then mv "$APP" "$tmp/old.app"; fi
if ! mv "$tmp/$APP_NAME.app" "$APP"; then
  [ ! -e "$tmp/old.app" ] || mv "$tmp/old.app" "$APP"
  die "Couldn't put the app in $FOLDER."
fi
echo "Installed. Open $APP_NAME from Spotlight, or from the Applications folder in your home folder."
exit 0
# shellcheck disable=SC2317  # not a command: bash never reads past exit
__PAYLOAD__
