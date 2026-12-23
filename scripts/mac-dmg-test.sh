#!/usr/bin/env bash
# Tries the .dmg on a Mac that has never had the app, as a browser's download: macOS must block it,
# and once someone clicks Open Anyway, the app and the viewer inside it must open without another block.
# Only for throwaway Macs, like mac-install-test.sh. Someone has to do the clicking.
#   bash scripts/mac-dmg-test.sh dist/Proxmox-SPICE-Manager.dmg
set -euo pipefail
dmg="${1:?usage: mac-dmg-test.sh DMG}"
app="/Applications/Proxmox SPICE Manager.app"
python="$app/Contents/MacOS/python"
viewer="$app/Contents/Helpers/Proxmox SPICE Viewer.app"
config="$HOME/.config/proxmox-spice"
if [ "${RUNNER_ENVIRONMENT:-}" != github-hosted ] && [ ! -e /opt/ci/throwaway ]; then
  echo "This test puts the app in /Applications, so it only runs on throwaway Macs." >&2
  exit 1
fi
if [ -e "$app" ]; then echo "The app is already here, so this test stops." >&2; exit 1; fi
rm -rf "$config"
ok() { echo "ok    $1"; }
fail() { echo "FAIL  $1"; exit 1; }
wait_for() {   # wait_for SECONDS COMMAND...
  local end=$((SECONDS + $1)); shift
  until "$@"; do [ "$SECONDS" -lt "$end" ] || return 1; sleep 0.5; done
}
app_runs() { pgrep -f "^$python " >/dev/null && [ -e "$config/.instance.lock" ]; }
viewer_runs() {   # known to macOS as an open app: one that is held back isn't
  local app_id; app_id="$(lsappinfo find bundleid=io.github.darthrater78.proxmox-spice-viewer)"
  [ -n "$app_id" ] && [[ "$(lsappinfo info -only pid "$app_id")" =~ [0-9] ]]
}

mark="0083;$(printf %x "$(date +%s)");Safari;$(uuidgen)"
xattr -w com.apple.quarantine "$mark" "$dmg"
mount="$(hdiutil attach -nobrowse "$dmg" | sed -n 's:.*\(/Volumes/.*\):\1:p')"
[ -L "$mount/Applications" ] || fail "no Applications folder to drag to"
ditto "$mount/Proxmox SPICE Manager.app" "$app"
hdiutil detach -quiet "$mount"
# As after dragging it in Finder: marked as a download (0083), and as moved by the user (0100).
# Without the second, macOS runs the app from a temporary copy elsewhere.
xattr -r -w com.apple.quarantine "0183${mark#0083}" "$app"
codesign --verify --deep --strict "$app" || fail "the signature after copying"
ok "copied to Applications, signature intact"

open "$app" || true
if wait_for 15 app_runs; then fail "macOS didn't block a downloaded app, so this test shows nothing"; fi
ok "macOS blocks the first opening"
echo "WAITING for Open Anyway in System Settings > Privacy & Security"
wait_for "${CLICK_SECONDS:-1500}" app_runs || fail "nobody allowed it, or it didn't open"
ok "the app opens after Open Anyway"

# Nothing answers there. It names no tls-port, so the viewer rightly warns about unencrypted TCP;
# the files Proxmox makes do name one.
vv="$(mktemp -d)/console.vv"
printf '[virt-viewer]\ntype=spice\nhost=192.0.2.1\nport=3128\npassword=none\ntitle=test\n' > "$vv"
/usr/bin/open -a "$viewer" "$vv" || fail "macOS refuses the viewer inside"
wait_for 20 viewer_runs || fail "the viewer inside is blocked"
sleep 3
viewer_runs || fail "the viewer inside closed again"
ok "the viewer inside opens without a second block"
codesign --verify --deep --strict "$app" || fail "using the app changed it"
ok "using the app leaves its signature intact"
