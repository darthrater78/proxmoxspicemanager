#!/usr/bin/env bash
# Builds dist/setup-proxmox-spice-manager-macos.sh, the one file that installs the Mac app:
# macos/install.sh with the version filled in and the app's files packed behind it.
# The viewer among them is built first when needed, which takes a Mac (see build-mac-viewer.sh).
set -euo pipefail
cd "$(dirname "$0")/.."

out=dist/setup-proxmox-spice-manager-macos.sh
version="$(bash scripts/version.sh)"
mkdir -p dist
viewer=dist/mac-viewer.tar.gz
for source in macos/viewer/spice-client.patch scripts/build-mac-viewer.sh icon.png proxmox-spice-manager.py; do
  if [ ! -e "$viewer" ] || [ "$source" -nt "$viewer" ]; then bash scripts/build-mac-viewer.sh; break; fi
done
python3 -I - "$version" "$out" <<'P'
import base64, gzip, io, sys, tarfile
from pathlib import Path

version, out = sys.argv[1:]
script = Path("macos/install.sh").read_text(encoding="utf-8").replace("@@VERSION@@", version)
if "@@" in script or not script.endswith("\n__PAYLOAD__\n"):
    sys.exit("build-mac.sh: macos/install.sh has a marker left, or doesn't end with __PAYLOAD__")
raw = io.BytesIO()
with tarfile.open(fileobj=raw, mode="w", format=tarfile.PAX_FORMAT) as t:  # reproducible: fixed order, owner, time
    for path in ("icon.png", "macos/requirements.txt", "proxmox-spice-manager.py", "dist/mac-viewer.tar.gz"):
        data = Path(path).read_bytes()
        info = tarfile.TarInfo(Path(path).name)
        info.size, info.mode = len(data), 0o600
        t.addfile(info, io.BytesIO(data))
b64 = base64.b64encode(gzip.compress(raw.getvalue(), mtime=0)).decode()
body = "\n".join(b64[i:i + 76] for i in range(0, len(b64), 76))
Path(out).write_text(script + body + "\n", encoding="utf-8")
P
chmod 755 "$out"
sed '/^__PAYLOAD__$/q' "$out" | sed '$d' | bash -n
echo "Built $out, version $version"
