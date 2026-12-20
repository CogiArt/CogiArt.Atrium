#!/bin/sh
# Installs Atrium on Debian/Ubuntu (with postgresql-common): PostgreSQL 19 from PGDG, the tool in /usr/lib/atrium, a link in
# /usr/local/sbin, then `atrium ensure` from the payload folder next to this script. Run as root. Safe to run again.
set -eu

PG_MAJOR=19
PAYLOAD_DIR=$(CDPATH='' cd -- "$(dirname -- "$0")" && pwd)
TOOL_SOURCE="$PAYLOAD_DIR/tool/atrium"
TOOL_TARGET=/usr/lib/atrium/atrium
TOOL_LINK=/usr/local/sbin/atrium
STT_TARGET=/usr/lib/atrium/stt
PGDG_SCRIPT=/usr/share/postgresql-common/pgdg/apt.postgresql.org.sh

fail() {
    printf 'atrium install: %s\n' "$1" >&2
    exit 1
}

[ "$(id -u)" -eq 0 ] || fail "run this script as root"
[ -r /etc/os-release ] || fail "cannot read /etc/os-release"
# shellcheck disable=SC1091
. /etc/os-release
case "${ID:-} ${ID_LIKE:-}" in
    *debian* | *ubuntu*) ;;
    *) fail "only Debian and Ubuntu are supported (found ${ID:-unknown})" ;;
esac
command -v apt-get >/dev/null 2>&1 || fail "apt-get not found"
[ -r "$PAYLOAD_DIR/SHA256SUMS" ] || fail "the payload has no SHA256SUMS file"
(cd "$PAYLOAD_DIR" && sha256sum --check --quiet SHA256SUMS) || fail "the payload does not match its SHA256SUMS; download it again"
[ -x "$TOOL_SOURCE" ] || fail "the payload has no tool at $TOOL_SOURCE"

export DEBIAN_FRONTEND=noninteractive
if [ ! -x "$PGDG_SCRIPT" ]; then
    apt-get update
    apt-get install -y postgresql-common
fi
[ -x "$PGDG_SCRIPT" ] || fail "postgresql-common did not provide $PGDG_SCRIPT"
"$PGDG_SCRIPT" -y
apt-get install -y "postgresql-$PG_MAJOR"

install -d -m 0755 /usr/lib/atrium
install -m 0755 "$TOOL_SOURCE" "$TOOL_TARGET"
ln -sfn "$TOOL_TARGET" "$TOOL_LINK"

if [ -d "$PAYLOAD_DIR/stt" ]; then
    rm -rf "$STT_TARGET.new"
    cp -a "$PAYLOAD_DIR/stt" "$STT_TARGET.new"
    rm -rf "$STT_TARGET"
    mv "$STT_TARGET.new" "$STT_TARGET"
fi

exec "$TOOL_TARGET" ensure --payload "$PAYLOAD_DIR" "$@"
