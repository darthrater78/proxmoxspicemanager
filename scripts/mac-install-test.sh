#!/usr/bin/env bash
# Installs the built Mac installer on a Mac that has never had the app, opens it, updates it and
# removes it. Only for throwaway Macs: it stops unless GitHub hosts this one or /opt/ci/throwaway exists.
#   bash scripts/mac-install-test.sh dist/setup-proxmox-spice-manager-macos.sh
set -euo pipefail
installer="${1:?usage: mac-install-test.sh INSTALLER}"
app="$HOME/Applications/Proxmox SPICE Manager.app"
python="$app/Contents/MacOS/python"
config="$HOME/.config/proxmox-spice"
if [ "${RUNNER_ENVIRONMENT:-}" != github-hosted ] && [ ! -e /opt/ci/throwaway ]; then
  echo "This test removes the app at the end, so it only runs on throwaway Macs." >&2
  exit 1
fi
if [ -e "$app" ] || [ -e "$config" ]; then echo "The app or its settings are already here, so this test stops." >&2; exit 1; fi
ok() { echo "ok    $1"; }
fail() { echo "FAIL  $1"; exit 1; }
pid() { pgrep -f "^$python " || true; }
wait_for() {   # wait_for WHAT COMMAND...: up to 30 seconds
  local what="$1"; shift
  for _ in $(seq 60); do if "$@"; then ok "$what"; return; fi; sleep 0.5; done
  fail "$what"
}
is_open() { [ -n "$(pid)" ] && [ -e "$config/.instance.lock" ]; }
is_ready() { [ -n "$(pid)" ] && [ -s "$config/connections.json" ]; }   # saved once nothing is missing
is_closed() { [ -z "$(pid)" ]; }
# macOS can refuse to open an app that closed a moment ago
open_app() { for _ in 1 2 3; do open "$app" && return; sleep 1; done; fail "macOS doesn't open it"; }

said="$(bash "$installer")"
[ -x "$python" ] || fail "no app"
ok "installed"
grep -q "^Installed" <<<"$said" || fail "it doesn't say that it is done"
viewer="$app/Contents/Helpers/Proxmox SPICE Viewer.app"
codesign --verify --deep --strict "$viewer" || fail "the viewer's signature"
"$viewer/Contents/MacOS/SpiceClient" --smoke-test >/dev/null 2>&1 || fail "the viewer doesn't start"
ok "the viewer is inside, starts and quits"
grep -qxF "APP_VERSION = \"$(plutil -extract CFBundleShortVersionString raw "$app/Contents/Info.plist")\"" \
  "$app/Contents/Resources/app/proxmox-spice-manager.py" || fail "the app and its Info.plist name different versions"
ok "one version"

"$python" -I - <<'P' || fail "the Keychain"
import keyring
from keyring.backends import macOS
assert isinstance(keyring.get_keyring(), macOS.Keyring), keyring.get_keyring()
keyring.set_password("proxmox-spice-manager-test", "a cluster", "not a real secret")
assert keyring.get_password("proxmox-spice-manager-test", "a cluster") == "not a real secret"
keyring.delete_password("proxmox-spice-manager-test", "a cluster")
P
ok "a secret goes into the Keychain and comes back"

mv "$viewer" "$HOME/moved.app"
open_app
wait_for "it opens like any app" is_open
sleep 5
[ -n "$(pid)" ] || fail "it closed again without the viewer"
[ ! -e "$config/connections.json" ] || fail "it went on without the viewer"
ok "without the viewer it waits at its setup window"
kill "$(pid)"
wait_for "it closes" is_closed

mv "$HOME/moved.app" "$viewer"
open_app
wait_for "with the viewer it goes on to its main window" is_ready
[ "$(stat -f %Lp "$config/connections.json")" = 600 ] || fail "others can read its settings"
ok "only this user can read its settings"
if bash "$installer" >/dev/null 2>&1; then fail "it was replaced while open"; fi
ok "it isn't replaced while open"
kill "$(pid)"
wait_for "it closes again" is_closed

touch "$app/Contents/old"
bash "$installer" >/dev/null
[ ! -e "$app/Contents/old" ] || fail "the old version is still there"
[ -s "$config/connections.json" ] || fail "an update lost the settings"
ok "an update replaces the app and keeps the settings"
rm -rf "$app"
[ -z "$(ls -A "$HOME/Applications")" ] || fail "something is left in Applications"
ok "removed, nothing else left in Applications"
