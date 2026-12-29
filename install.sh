#!/usr/bin/env bash
# Install the Linux Wuber Helper from the latest GitHub release.
#   curl -fsSL https://raw.githubusercontent.com/uncleLukie/wuber-helper-linux/main/install.sh | bash
set -euo pipefail

repo='uncleLukie/wuber-helper-linux'
prefix="${PREFIX:-$HOME/.local}"
api="https://api.github.com/repos/${repo}/releases/latest"

need() {
  command -v "$1" >/dev/null 2>&1 || { echo "Need $1 to install Wuber Helper." >&2; exit 1; }
}

need curl
need tar
need uname
need sha256sum
need python3

arch=$(uname -m)
case "$arch" in
  x86_64) rid=linux-x64 ;;
  aarch64|arm64) rid=linux-arm64 ;;
  *) echo "Unsupported CPU: $arch" >&2; exit 1 ;;
esac

echo "Looking up the latest Wuber Helper release..."
if ! json=$(curl -fsSL -H 'Accept: application/vnd.github+json' -H 'User-Agent: wuber-helper-install' "$api"); then
  echo "No Linux release is published yet. See https://github.com/${repo}/releases" >&2
  exit 1
fi
eval "$(python3 - "$rid" "$json" <<'PY'
import json, sys
rid, raw = sys.argv[1], sys.argv[2]
data = json.loads(raw)
tag = data.get("tag_name") or ""
asset = f"WuberHelper-{tag}-{rid}.tar.gz"
url = ""
sums = ""
for item in data.get("assets") or []:
    name = item.get("name")
    href = item.get("browser_download_url") or ""
    if name == asset:
        url = href
    elif name == "SHA256SUMS":
        sums = href
print(f"tag={tag!r}")
print(f"asset={asset!r}")
print(f"url={url!r}")
print(f"sum_url={sums!r}")
PY
)"

if [[ -z "${tag}" || -z "${url}" || -z "${sum_url}" ]]; then
  echo "No Linux release is published yet. See https://github.com/${repo}/releases" >&2
  exit 1
fi

tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT

echo "Downloading ${asset}..."
curl -fsSL -o "$tmp/$asset" "$url"
curl -fsSL -o "$tmp/SHA256SUMS" "$sum_url"
(cd "$tmp" && grep "  ${asset}\$" SHA256SUMS | sha256sum -c -)

mkdir -p "$prefix/lib" "$prefix/bin" "$prefix/share/applications" "$prefix/share/icons/hicolor/256x256/apps"
rm -rf "$prefix/lib/wuber-helper"
mkdir -p "$prefix/lib/wuber-helper"
tar -C "$prefix/lib/wuber-helper" -xzf "$tmp/$asset"
chmod 755 "$prefix/lib/wuber-helper/wuber-helper"
ln -sfn "$prefix/lib/wuber-helper/wuber-helper" "$prefix/bin/wuber-helper"

if [[ -f "$prefix/lib/wuber-helper/wuber-helper.png" ]]; then
  cp "$prefix/lib/wuber-helper/wuber-helper.png" "$prefix/share/icons/hicolor/256x256/apps/wuber-helper.png"
fi

cat > "$prefix/share/applications/wuber-helper.desktop" <<EOF
[Desktop Entry]
Type=Application
Version=1.0
Name=Wuber Helper
Comment=Keeps the Wuber list up to date
Exec=$prefix/bin/wuber-helper
Icon=wuber-helper
Terminal=false
Categories=Game;
Keywords=wow;warcraft;wuber;
StartupNotify=true
EOF

if command -v update-desktop-database >/dev/null 2>&1; then
  update-desktop-database "$prefix/share/applications" >/dev/null 2>&1 || true
fi

echo
echo "Installed Wuber Helper ${tag}"
echo "  $prefix/bin/wuber-helper"
if [[ ":$PATH:" != *":$prefix/bin:"* ]]; then
  echo "Add $prefix/bin to PATH, or start it from the app menu."
fi
echo "On Hyprland, Super+F then type wuber."
