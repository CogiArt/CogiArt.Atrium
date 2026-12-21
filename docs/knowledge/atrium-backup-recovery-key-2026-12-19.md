# Atrium backups, restore, recovery key and second target (state 2026-12-19)

Implemented in CogiArt.Atrium (main, CI green): tasks 4.1-4.7, 4.6a, 4.9, and slice 1 of 4.8.

## Backups
- `atrium backup (--app <id> | --all) [--reason ...]` writes one encrypted `.atrbak` per app into `backups\<app>\`. Nightly task `\Atrium\Nightly backup` runs as SYSTEM at 02:30 plus up to 30 min random delay. Retention 14 days; the newest backup and a `pre-upgrade`/`pre-delete` backup of the last 24 h are never deleted; a failed run deletes nothing.
- Format: 4-byte header length + JSON header + AES-256-GCM sections (1 MiB chunks). Wraps of the data key: machine (DPAPI key ring), app, recovery (ECDH P-256 + HKDF + AES-GCM). Header trust rule: nothing in a header decides anything; folder name, registry and file name do.
- The dump comes from the role `atrium_backup` (pg_read_all_data) with `pg_dump --snapshot` inside a REPEATABLE READ transaction. `unregister-app` first takes a `pre-delete` backup (a failed one stops it).

## Recovery key (task 4.7)
- Shown once on a real console (`atrium rotate-recovery-key`, or `ensure --recovery-key interactive`); 14 groups, last group is a checksum, typed back to confirm. Atrium never stores it, the registry only keeps the public half and the fingerprint.
- Without it a backup cannot be restored on another computer. Silent installs defer it: registry state `missing`, and `atrium status` exits **12** (8 still wins when unhealthy) until a key exists. Consumers that treat non-zero as broken must read the JSON instead.
- Rotation re-wraps every backup the machine key opens (never `app-made\`); copies elsewhere keep the old wrap and need the OLD key. Known gap: a rotation killed between saving the key and re-wrapping leaves files on the old wrap (rerun creates a new key).
- Key helper (4.8, done): `atrium-keyhelper.exe` (WinForms, `requireAdministrator`, in the payload folder `keyhelper\`) only creates the FIRST key, names an existing one by fingerprint, ignores all arguments/URL parameters, one instance via mutex `Global\Atrium.KeyHelper`. `ensure` registers `HKLM\SOFTWARE\Classes\atrium-keyhelper` (command without `%1`), `remove` deletes it; a payload without the helper removes a stale scheme. Not done (low): idle timeout and capture exclusion for the key window.
- Linux (P5, partly): `LinuxAtriumLayout`, `SystemdUnits`, `PgIdentWriter`, `installer/linux/install.sh` exist; the Linux ensure/register/backup wiring does not.

## Restore (task 4.6)
- `atrium restore --app <id> --backup <file> [--recovery-key-prompt]`: keys checked first (exit 9), dump loaded into `<db>_restore`, row counts compared (exit 10), then rename swap; the old DB stays as `<db>_prerestore_<time>`. Verification SQL is fully qualified and run after `RESET ALL`/`REASSIGN OWNED`, because the restored DB is untrusted. Counting uses per-table `count(*) FROM ONLY` (win-arm64 PG has no `query_to_xml`).
- Limits: a machine wrap that fails to unwrap never falls back to the recovery key; a tool killed between the two renames is not self-healed; untrusted extensions in a dump make restore fail with exit 10.

## Second backup target (task 4.9)
- `atrium backup-target (--set <folder|share> | --clear)`; probe-tested. After each run finished files are copied to `<target>\<app>\` (.partial + rename), nothing there is ever deleted. `status` shows `none (backups only on this disk)` or the last complete copy and warns after 26 h. The nightly SYSTEM account reaches shares only as the computer account (domain) or anonymously (workgroup).
