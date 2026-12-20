#!/bin/sh
# Builds the Linux payload folder: tool/atrium (single file, self-contained), stt/ (Klacks.Stt from pins/stt.json, cloned at its tag and
# refused unless the tag is the pinned commit) with stt/stt-version.txt, and install.sh.
# Usage: save-atrium-payload-linux.sh <rid linux-x64|linux-arm64> <atrium version> <output folder>
set -eu

[ "$#" -eq 3 ] || { echo "usage: $0 <rid> <version> <output folder>" >&2; exit 2; }
RID=$1
VERSION=$2
OUT=$3
case "$RID" in linux-x64 | linux-arm64) ;; *) echo "unsupported rid $RID" >&2; exit 2 ;; esac
ROOT=$(CDPATH='' cd -- "$(dirname -- "$0")/.." && pwd)
PIN="$ROOT/pins/stt.json"
STT_VERSION=$(jq -r .version "$PIN")
STT_COMMIT=$(jq -r .commit "$PIN")
STT_REPOSITORY=$(jq -r .repository "$PIN")
WORK=$(mktemp -d)
trap 'rm -rf "$WORK"' EXIT

rm -rf "$OUT"
mkdir -p "$OUT/tool" "$OUT/stt"
dotnet publish "$ROOT/src/Atrium.Tool/Atrium.Tool.csproj" -c Release -r "$RID" -o "$OUT/tool" "-p:Version=$VERSION" -nologo
git clone --quiet --depth 1 --branch "v$STT_VERSION" "$STT_REPOSITORY" "$WORK/stt-source"
HEAD_COMMIT=$(git -C "$WORK/stt-source" rev-parse HEAD)
[ "$HEAD_COMMIT" = "$STT_COMMIT" ] || { echo "Klacks.Stt v$STT_VERSION is $HEAD_COMMIT, not the pinned $STT_COMMIT" >&2; exit 1; }
dotnet publish "$WORK/stt-source/Klacks.Stt/Klacks.Stt.csproj" -c Release -r "$RID" --self-contained true -o "$OUT/stt" -nologo
printf '%s' "$STT_VERSION" > "$OUT/stt/stt-version.txt"
cp "$ROOT/installer/linux/install.sh" "$OUT/install.sh"
chmod 0755 "$OUT/install.sh" "$OUT/tool/atrium"
(cd "$OUT" && find . -type f -print0 | sort -z | xargs -0 sha256sum > "$WORK/SHA256SUMS" && mv "$WORK/SHA256SUMS" SHA256SUMS)
