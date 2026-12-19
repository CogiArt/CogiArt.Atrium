# Klacks.Atrium

Atrium is the shared base of Distill, Pennino and Regista: one PostgreSQL and one Klacks.Stt per machine or server, on Windows,
Linux and in Docker alike. Each app gets its own database and its own restricted role, created when the app is installed; the
app never sees the administrator credential. Atrium backs up every app database separately each night and before every upgrade.

Klacks itself does not use Atrium.

Status: in development. On Windows, `ensure`, `status`, `register-app`, `unregister-app` and `remove` work (phases P1 and P2).
Speech (P3), backups (P4), Linux (P5) and Docker (P6) follow.
Specification: [`docs/specs/2026-12-18-atrium-design.md`](docs/specs/2026-12-18-atrium-design.md), plan:
[`docs/plans/2026-12-18-atrium-implementation.md`](docs/plans/2026-12-18-atrium-implementation.md).

## Commands (Windows, elevated)

- `atrium ensure [--payload <folder>]`: install, update or repair Atrium from the bundled payload. An older payload keeps the newer
  Atrium (exit 0).
- `atrium register-app --app <id> --service-account <account> --service-name <name> --secrets-out <folder> …`: create or repair the
  app's database, role and secrets folder (key-per-file).
- `atrium unregister-app --app <id> [--delete-data]`: keeps the data by default (database renamed `<db>_retained_<date>`, role
  disabled). A later `register-app` re-attaches it. When the last app is gone, Atrium removes itself and keeps the data.
- `atrium remove [--delete-data]`: refused with exit 4 while apps are registered.
- `atrium status [--public] [--json]`: health of Atrium and its apps (`--public` works without elevation).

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

License: AGPL-3.0-only (see `LICENSE`).
