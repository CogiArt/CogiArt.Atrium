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
  app's database, role and secrets folder (key-per-file). `--models a,b` records the speech models the app needs and downloads them
  after the registration (several hundred MB each; `--no-model-download` records only). Without `--models` nothing is downloaded and a
  registered app keeps the models it has. Exit 11: the app is registered but a model could not be installed; repeat `register-app` or
  run `atrium models add`. An app id with `_` is refused while speech is installed (the speech client name has no `_`).
- `atrium models add|remove --app <id> --model <id>`: change the speech models an app needs. `add` installs the model through the speech
  service (admin token, never an app key); `remove` deletes the model folder when no registered app needs it any more. Models are
  `parakeet-tdt-0.6b-v3-int8`, `ribbon-1-int8` and `supertonic-3-int8`.
- `atrium unregister-app --app <id> [--delete-data]`: keeps the data by default (database renamed `<db>_retained_<date>`, role
  disabled). A later `register-app` re-attaches it. Models stay installed, since apps share them and they are expensive to download
  again; `atrium models remove` frees the space once no app needs a model. When the last app is gone, Atrium removes itself and keeps the data.
- `atrium remove [--delete-data]`: refused with exit 4 while apps are registered.
- `atrium status [--public] [--json]`: health of Atrium, the speech service (state, port, version, installed models) and its apps. `--public` works without
  elevation and shows no path. Exit 8 when PostgreSQL or the speech service does not answer.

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
