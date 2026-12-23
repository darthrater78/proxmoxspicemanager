#!/usr/bin/env bash
# Print the app version, after checking that every place declaring it agrees.
# The Windows, Linux and Mac apps share one version number (see CHANGELOG.md).
set -euo pipefail
cd "$(dirname "$0")/.."

expected="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' windows/ProxmoxSpiceManager.csproj)"
status=0

# No associative array here: macOS ships bash 3.2, which has none.
check() {  # check <where it is declared> <version found there>
  if [ -z "$2" ]; then
    echo "version.sh: no version found in $1" >&2
    status=1
  elif [ "$2" != "$expected" ]; then
    echo "version.sh: $1 declares $2, csproj declares $expected" >&2
    status=1
  fi
}
check "windows/ProxmoxSpiceManager.csproj" "$expected"
check "proxmox-spice-manager.py APP_VERSION" "$(sed -n 's/^APP_VERSION = "\(.*\)"$/\1/p' proxmox-spice-manager.py)"
check "proxmox-spice-manager.py docstring" "$(sed -n 's/^VERSION \(.*\)$/\1/p' proxmox-spice-manager.py)"

# Date versions: YYYY.MM.DD, then -2, -3 for more releases that day (CHANGELOG.md)
if ! [[ $expected =~ ^[0-9]{4}\.[0-9]{2}\.[0-9]{2}(-[0-9]+)?$ ]]; then
  echo "version.sh: '$expected' is not a date version (YYYY.MM.DD or YYYY.MM.DD-N)" >&2
  status=1
fi

[ "$status" -eq 0 ] && echo "$expected"
exit "$status"
