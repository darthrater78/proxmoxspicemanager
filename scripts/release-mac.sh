#!/usr/bin/env bash
# Adds the Mac installer and .dmg in dist/ to a draft release and publishes the release.
#   bash scripts/release-mac.sh v2026.12.23            # --check only compares, and changes nothing
# What is published are the very files that were tested. Every file of ours in the installer must be
# the one in the tagged commit, and the app in the .dmg the same as that installer makes.
# release.yml makes the draft when the tag is pushed.
set -euo pipefail
cd "$(dirname "$0")/.."

repo=darthrater78/proxmoxspicemanager
file=setup-proxmox-spice-manager-macos.sh
dmg=Proxmox-SPICE-Manager.dmg
tag="${1:?usage: release-mac.sh TAG [--check]}"
die() { echo "release-mac.sh: $*" >&2; exit 1; }

if [ "${2:-}" = --check ]; then
  commit="$(git rev-parse --verify --quiet "$tag^{commit}")" || die "no commit $tag here"
else
  commit="$(git ls-remote "https://github.com/$repo.git" "refs/tags/$tag" "refs/tags/$tag^{}" | tail -1 | cut -f1)"
  [ -n "$commit" ] || die "GitHub has no tag $tag"
  git cat-file -e "$commit^{commit}" 2>/dev/null || git fetch -q origin "$commit"
fi

for source in LICENSE macos/first-opening.txt macos/licenses scripts/build-mac-dmg.sh; do
  git diff --quiet "$commit" -- "$source" || die "$source differs from the one in $tag"
done
# The viewer is made from these; build-mac.sh rebuilds it when one is newer
for source in macos/viewer/spice-client.patch scripts/build-mac-viewer.sh icon.png; do
  git show "$commit:$source" | cmp -s - "$source" || die "$source differs from the one in $tag"
  [ dist/mac-viewer.tar.gz -nt "$source" ] || die "the viewer is older than $source; run build-mac.sh and test again"
done

python3 -I - "dist/$file" "$commit" "$tag" <<'P'
import base64, io, re, subprocess, sys, tarfile
from pathlib import Path
path, commit, tag = sys.argv[1:]
def committed(name): return subprocess.run(["git", "show", f"{commit}:{name}"], check=True, capture_output=True).stdout
head, mark, payload = Path(path).read_bytes().partition(b"\n__PAYLOAD__\n")
version = re.search(rb'^VERSION="(.+)"$', head, re.M).group(1).decode()
if mark and tag != f"v{version}" and not tag.startswith(f"v{version}-"):
    sys.exit(f"release-mac.sh: the installer is version {version}, not {tag}")
if head + mark != committed("macos/install.sh").replace(b"@@VERSION@@", version.encode()):
    sys.exit(f"release-mac.sh: the installer's script isn't macos/install.sh from {tag}")
expected = {"icon.png": committed("icon.png"), "requirements.txt": committed("macos/requirements.txt"),
            "proxmox-spice-manager.py": committed("proxmox-spice-manager.py"),
            "mac-viewer.tar.gz": Path("dist/mac-viewer.tar.gz").read_bytes()}
with tarfile.open(fileobj=io.BytesIO(base64.b64decode(payload)), mode="r:gz") as t:
    found = {m.name: t.extractfile(m).read() for m in t.getmembers()}
wrong = sorted(n for n in found.keys() | expected.keys() if found.get(n) != expected.get(n))
if wrong: sys.exit(f"release-mac.sh: not the same as in {tag}: {', '.join(wrong)}")
P
work="$(mktemp -d)"
trap 'hdiutil detach -quiet "$work/disk" 2>/dev/null || true; rm -rf "$work"' EXIT
mkdir "$work/disk" "$work/again"
hdiutil attach -quiet -nobrowse -readonly -mountpoint "$work/disk" "dist/$dmg"
bash scripts/build-mac-dmg.sh --app "$work/again"
app="Proxmox SPICE Manager.app"
diff -r "$work/again/$app" "$work/disk/$app" >/dev/null || die "the app in $dmg isn't the one the installer makes"
codesign --verify --deep --strict "$work/disk/$app"
cmp -s macos/first-opening.txt "$work/disk/How to open it the first time.txt" || die "the text in $dmg differs"
hdiutil detach -quiet "$work/disk"
echo "The installer and the .dmg in dist/ match $tag"
if [ "${2:-}" = --check ]; then exit 0; fi

[ "$(gh release view "$tag" -R "$repo" --json isDraft -q .isDraft)" = true ] || die "$tag has no draft release"
gh release download "$tag" -R "$repo" -p SHA256SUMS -D "$work"
{ grep -vE " ($file|$dmg)\$" "$work/SHA256SUMS"; (cd dist && shasum -a 256 "$file" "$dmg"); } > "$work/sums"
mv "$work/sums" "$work/SHA256SUMS"
gh release upload "$tag" -R "$repo" --clobber "dist/$file" "dist/$dmg" "$work/SHA256SUMS"
gh release edit "$tag" -R "$repo" --draft=false
echo "Published https://github.com/$repo/releases/tag/$tag"
