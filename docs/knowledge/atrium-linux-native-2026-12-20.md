# Atrium on Linux (Debian/Ubuntu), state 2026-12-20

Implemented in CogiArt.Atrium main, proven in CI on ubuntu-latest with PGDG postgresql-19 and the real pinned Klacks.Stt (jobs `linux-elevated`, `linux-install`). Spec 8.x, plan phase P5.

## Layout
- `/etc/atrium` (registry 0644, `admin` 0700), `/var/lib/atrium` (backups root 0711, `speech`, `stt-models`), program root `/usr/lib/atrium` (`atrium`, `stt/`).
- Own PostgreSQL cluster `19/atrium` (port from 5580), unit `atrium-postgres.service`, pg_hba rendered whole (local peer lines, reject for the rest), pg_ident map `atrium`. The distribution `main` cluster is never touched.
- Roles: `atrium_backup` (peer from root) and `atrium_restore` (peer from root, only while a restore runs, unprivileged, no password).

## Apps
- An app is a Linux user whose primary group has the same name. `register-app` creates role + DB without password (peer through the socket), backup folders, the key ring folder (0700, owned by the app user), and the env file (`0640 root:<group>`, created with CreateNew, exact path recorded in the registry).
- With speech installed the env file also holds `Speech__ApiKey` and `Speech__LocalSttUrl`; only the hash goes to `speech/clients` (0640 root:atrium-speech).
- `unregister-app` keeps data by default (rename + NOLOGIN) or `--delete-data` (drops DB, the `_prerestore_` copies owned by the role, and the role); takes a pre-delete backup first.

## Speech
- Own user `atrium-speech`, unit `atrium-speech.service`; admin token file 0400 owned by the speech user (Klacks.Stt refuses wider keys). systemd `WorkingDirectory=` and `EnvironmentFile=` must NOT be quoted.
- `atrium models add|remove` goes through the speech service API; port owner check uses `ss` + the unit's MainPID.

## Commands
All commands work on Linux as root: ensure, status, register-app, unregister-app, backup, restore, models, rotate-recovery-key (console only), backup-target, remove (exit 4 with apps; keeps data; `--delete-data` drops only the Atrium cluster after the marker check).
- Restore from the app's `app-made` folder needs `--confirm-app-made`.
- Backup unit has NoNewPrivileges, ProtectHome, PrivateTmp. Nightly timer about 02:10.

## Install and payload
`scripts/save-atrium-payload-linux.sh <rid> <version> <out>` builds tool + Stt (checked against the commit in `pins/stt.json`) + `install.sh` + `SHA256SUMS`. `install.sh` verifies the checksums, installs PGDG PostgreSQL 19, copies tool and `stt/`, runs `ensure`. arm64 payload is only built in CI, never run.

## Pitfalls found on the way
- `ensure` after a keep-data `remove` must reuse the old install id, port and backup settings, or it refuses its own cluster.
- Status must ask the speech service itself; the TCP socket answering is not health.
- A restore leaves `<db>_prerestore_<time>` owned by the app role; delete-data must drop it before the role.

Open: Hostinger manual run (owner via PC 1), real model download test, arm64 run proof, release workflow. See `docs/release-readiness.md`.
