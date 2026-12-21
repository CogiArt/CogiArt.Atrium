# CogiArt.Atrium

Atrium is the shared base of Auditus, Dictor, Ratio and Ianus: one PostgreSQL and one Klacks.Stt per machine or server, on Windows,
Linux and in Docker alike. Each app gets its own database and its own restricted role, created when the app is installed; the
app never sees the administrator credential. Atrium backs up every app database separately each night and before every upgrade.

Klacks itself does not use Atrium.

Status: in development, no release yet (see [`docs/release-readiness.md`](docs/release-readiness.md)). Windows and Debian/Ubuntu Linux
have the full command set (ensure, status, register-app, unregister-app, remove, models, backup, restore, recovery key, backup-target).
Docker (P6) follows.
Specification: [`docs/specs/2026-12-18-atrium-design.md`](docs/specs/2026-12-18-atrium-design.md), plan:
[`docs/plans/2026-12-18-atrium-implementation.md`](docs/plans/2026-12-18-atrium-implementation.md).

## Install on Linux (Debian, Ubuntu)

Run as root from the payload folder (it carries `install.sh`, `tool/`, `stt/` and `SHA256SUMS`; the script refuses a payload that does not match
its checksums): `sudo sh install.sh`. It adds PostgreSQL 19 from the PGDG repository, copies the tool to `/usr/lib/atrium`, links
`/usr/local/sbin/atrium`, and runs `atrium ensure`. Atrium uses its own cluster `19/atrium` (port from 5580) and never touches the
distribution's `main` cluster. Run again at any time to update or repair.

- Every command in the list below works the same on Linux, as root. An app is a Linux user: `atrium register-app --app <id> --service-account <user>
  --service-name <unit> --secrets-out <env file>` creates a role without password (peer login through the socket) and writes the env
  file (`0640 root:<user>`) with the connection and speech settings. The user's primary group must have the same name.
- Backups go to `/var/lib/atrium/backups/<app>/`, nightly through `atrium-backup.timer` (about 02:10). The recovery key works as on Windows
  (`atrium rotate-recovery-key` on a terminal).
- Restore: `atrium restore --app <id> --backup <file>`. A file from the app's `app-made` folder needs `--confirm-app-made`.
- Remove: `atrium remove` keeps the data; `atrium remove --delete-data` drops the Atrium cluster, the speech user and the Atrium folders. It
  is refused (exit 4) while apps are registered.

## Commands (Windows, elevated; on Linux as root with the same names)

- `atrium ensure [--payload <folder>]`: install, update or repair Atrium from the bundled payload. An older payload keeps the newer
  Atrium (exit 0).
- `atrium register-app --app <id> --service-account <account> --service-name <name> --secrets-out <folder> …`: create or repair the
  app's database, role and secrets folder (key-per-file). `--models a,b` records the speech models the app needs and downloads them
  after the registration (several hundred MB each; `--no-model-download` records only). Without `--models` nothing is downloaded and a
  registered app keeps the models it has. Exit 11: the app is registered but a model could not be installed; repeat `register-app` or
  run `atrium models add`. `--atrium-min-version X.Y.Z`: the oldest Atrium the app accepts; exit 13 and nothing changed when the installed one is older. An app id with `_` is refused while speech is installed (the speech client name has no `_`).
- `atrium models add|remove --app <id> --model <id>`: change the speech models an app needs. `add` installs the model through the speech
  service (admin token, never an app key); `remove` deletes the model folder when no registered app needs it any more. Models are
  `parakeet-tdt-0.6b-v3-int8`, `ribbon-1-int8` and `supertonic-3-int8`.
- `atrium unregister-app --app <id> [--delete-data]`: keeps the data by default (database renamed `<db>_retained_<date>`, role
  disabled). A later `register-app` re-attaches it. Models stay installed, since apps share them and they are expensive to download
  again; `atrium models remove` frees the space once no app needs a model. When the last app is gone, Atrium removes itself and keeps the data.
- `atrium remove [--delete-data]`: refused with exit 4 while apps are registered.
- `atrium status [--public] [--json]`: health of Atrium, the speech service (state, port, version, installed models) and its apps. `--public` works without
  elevation and shows no path. Exit 8 when PostgreSQL or the speech service does not answer, exit 12 when everything is healthy but there is no recovery key yet.

## Backups, restore and the recovery key

- `atrium backup (--app <id> | --all) [--reason ...]`: one encrypted `.atrbak` file per app in `backups\<app>\` (database dump, key ring
  folder and certificate if the app registered them). A task runs it every night at 02:30 as SYSTEM; backups are kept 14 days (a
  `pre-*` backup 14 days after the next nightly; the newest backup and a `pre-upgrade`/`pre-delete` backup of the last 24 hours are never
  deleted; a failed night deletes nothing). `unregister-app` takes a `pre-delete` backup first, because a kept database is not covered
  by the nightly run.
- **The recovery key is the only way to restore a backup on another computer.** It is 14 groups of letters and digits, shown once during
  an interactive setup or by `atrium rotate-recovery-key`, and **Atrium never stores it**. The last group is a checksum, so a typing
  mistake is caught. Treat it like a master password. Without it, a backup cannot be restored on another machine, and if this computer
  is lost too, the data is lost. Silent installs do not create a key: `atrium status` then warns "no recovery key yet" and exits 12 until
  `atrium rotate-recovery-key` has been run. Backups made on this computer can always be restored here without the key.
- `atrium rotate-recovery-key`: creates the key, or replaces it and re-wraps the backups this computer can open. Copies of older backups
  (NAS, other disks) keep the old wrap and still need the OLD key; backups whose machine key is gone cannot be re-wrapped.
- `atrium backup-target (--set <folder-or-share> | --clear)`: an optional second place for the backups, a folder on another disk or a
  network share (`\\nas\backups`). After every backup run the finished `.atrbak` files are copied there (`<target>\<app>\`); nothing
  at the target is ever deleted or changed, so you decide how long copies are kept. The files are encrypted already. The nightly run is SYSTEM:
  on a network share it acts as the computer account (in a domain) or anonymously (in a workgroup), so for a plain workgroup share use a
  folder on a local or attached disk instead. `atrium status` shows `none (backups only on this disk)`
  until one is set, and warns when the last complete copy is older than 26 hours.
- `atrium-keyhelper.exe` (and the URL scheme `atrium-keyhelper:`, registered by `ensure`, no start-menu entry): a small window that creates the
  FIRST recovery key for an installation that deferred it. It asks for administrator rights, ignores everything a link carries,
  shows the key once (not copyable by the program), never writes it to the clipboard, a file or a log, and only one window can be open.
  When a key exists it names the fingerprint and points to `atrium rotate-recovery-key`; it never replaces a key.
- `atrium restore --app <id> --backup <file> [--recovery-key-prompt]`: the app must be registered. The key is checked first (exit 9 for
  a missing, mistyped or foreign key, nothing changed), the dump is loaded into `<db>_restore`, row counts are compared with the backup
  (exit 10 on any mismatch, the live database untouched), then the databases are swapped by rename; the old one stays as
  `<db>_prerestore_<time>` until you drop it. A missing key ring folder or certificate file of the app is put back, an existing one never
  overwritten.

## dev-provision (developer machines, Debug builds only)

`atrium dev-provision --app <id> --target "Host=localhost;Port=5434[;Username=postgres]" --project <csproj>` creates the app's role
and database on your own PostgreSQL server and writes `ConnectionStrings:Default` into the project's user secrets. The administrator
password comes only from the environment variable `ATRIUM_DEV_PG_ADMIN`. It runs without elevation.

- The target may only name one Host, a Port and a Username. A password in it is refused (exit 2).
- A server that belongs to Atrium is refused (exit 1): one with any `atrium_*` role, or a local one whose data folder has the Atrium
  cluster marker.
- dev-provision tags what it creates (`COMMENT … IS 'atrium_dev_provision'`) and never touches a role or database of the app's name
  that it did not create (exit 1, nothing changed). A second run re-uses its own objects with a new password.
- If a run stops between creating the role and tagging it, the next run refuses that role as foreign. Then drop it by hand
  (`DROP DATABASE IF EXISTS <app>; DROP ROLE <app>;`, after checking that no real installation uses it) and run again.

Notes: the models mutex (`Global\Atrium.Models`) has no explicit access list, like the provisioning mutex; the worst a local user can do
with it is delay an install (denial of service, no privilege gain).

License: AGPL-3.0-only (see `LICENSE`).
