# Release readiness for the first tag v0.1.0

Status 2026-12-20, written by the Atrium session on PC 2. No tag is set; tags are the owner's decision (via PC 1).

## Works and is proven in CI

| Area | Windows | Linux (Debian/Ubuntu, PGDG 19) |
|---|---|---|
| ensure, status, register-app, unregister-app, remove | yes (`windows-elevated`) | yes (`linux-elevated`, `linux-install`) |
| Speech service, client key per app, models | yes | yes (no real model download in CI) |
| backup, restore, recovery key, backup-target | yes | yes |
| Payload build | `Save-AtriumPayload.ps1` | `scripts/save-atrium-payload-linux.sh` (arm64 only built, not run) |
| Installed CLI end to end | `windows-elevated` | `linux-install` |

## Missing before a first tag

Blocking for a release that apps can consume:

1. **Task 2.7 versioning**: done in code. `register-app --atrium-min-version` (exit 13); `payload.json` carries `channel` (`dev` default, `release` for tag runs of the release workflow); a release payload refuses an intact installed copy of the same version with other files ("two different builds") and repairs a damaged one. The tag-order check lives in `release.yml` and has not run on a real tag. The release-channel rule is covered by unit tests only, not by a real elevated `ensure` with a release payload.
2. **Release workflow** `release.yml` exists: tag `vX.Y.Z` (refused unless newer than every earlier tag) builds the four payloads (win-x64, win-arm64, linux-x64, linux-arm64) and opens a DRAFT pre-release; `workflow_dispatch` with a version is a dry run (run 50578992402 green on all four payloads). The draft-release job itself has never run (needs a tag).
3. **P10.1/P10.2**: `installer/windows/Atrium.iss.inc` is proven by CI job `inno-silent` (windows-latest, elevated): a sample setup built from the real win-x64 payload installs with /VERYSILENT, registers the app, creates no recovery key, and its silent uninstaller unregisters it and keeps the data (retained entry). Found and fixed by it: the include ran before the payload was unpacked (now ssPostInstall), looked for the tool at an invented path (now read from the ARP entry), and register-app needs the parent of the secrets folder (created). Not proven: the interactive recovery-key prompt, the delete-data Yes path, models download, arm64 Windows; the owner steps for these are in `docs/owner-manual-tests.md`.
4. **Linux arm64 run proof**: the linux-arm64 payload builds on a real arm64 runner, but `linux-install` runs x64 only. Windows arm64 has its elevated CI leg.
5. **Owner-gated** (nothing here is mine to do): Hostinger manual Linux run (via PC 1); key helper window glance and the Uninstall click (PC 1, elevated); NuGet publish go; P7 push go (CogiArt.Common main untouched until then); the v0.1.0 tag go; second backup copy on PC 2.
6. **Signing** is outside this repo (shared signing package with Auditus). Unsigned Windows payloads must not be called a release.

Not blocking for v0.1.0 but promised in the spec:

- **P6 Docker** (per slice):
  - 6.1a **built**: `docker/Dockerfile` (tool + PostgreSQL 19 client; the tool answers in it) and `docker/compose.atrium.yaml`, validated by `docker compose config`.
  - 6.1b **built** (CI job `docker`, run 50609499704): the compose services really start: `atrium-postgres` (postgres:19, password from a secret file) becomes healthy and reports major 19; `atrium-speech` (pinned Klacks.Stt image) stays up with its admin key as a 0400 secret owned by uid 1654 (the image refuses a wider file). Nothing is published to the host (printed in the log, not asserted).
  - 6.1c **built** (CI run 50769882179): `atrium ensure` inside the image (`ATRIUM_DOCKER=1`) as the compose job `atrium-provision` (profile `provision`): TCP admin with the `atrium-admin` secret, backup role with its password in the admin volume, registry in the registry volume (the `flock` lock files moved to the admin volume with 6.1d); a second run repairs. CI runs it twice and checks registry, role and that the password is not in the registry. Not built there: speech registration, key ring, recovery key.
  - 6.1d **built** (CI run 51035949123, step "Register two apps with their own secrets volumes"): `atrium register-app` in the image: password-based login role and own database, `ConnectionStrings__Default` and `Atrium__RegistryPath` as key-per-file in the app's secrets volume (folder 0500, files 0400, owned by the app's uid), registry entry; the connection string requires SCRAM, so the app needs Npgsql 10 or newer. Every command other than `ensure`, `register-app` and `unregister-app` is refused in Docker (exit 2). Left out: speech client key, key ring (`--keyring-*`), speech models, app backup key, backup, restore and status commands. Open: PUBLIC can still connect to the maintenance database `postgres` (the container's pg_hba.conf is not Atrium's).
  - 6.1e **built** (CI run 51196976023): `atrium unregister-app` in Docker, keeping the data only: connection string deleted if the secrets volume is mounted at the recorded folder (otherwise the command says so and succeeds), role NOLOGIN, its sessions in every database ended, database renamed to the retained name (an app without a database gets no retained entry, unless an older retained one exists, which is then recorded; a retained entry whose databases are gone is dropped on the next run); `register-app` refuses when the registry calls an app registered but only its retained database exists; `register-app` attaches it again with a new password; a second run succeeds. Unlike Windows and Linux there is no pre-delete backup (no backup job), Atrium is not removed with the last app, and `--delete-data` is refused (exit 2). Covered by unit tests on Windows; the CI step "Unregister one app keeps its data, and register-app brings it back" has not run.
- **File locks by other accounts** (an account that can open a file can lock it and make the tool fail):
  - Linux, reads: proven in CI (run 51177896422) that an app could `flock` `atrium.json` in its read-only registry mount and make `ensure` and `register-app` fail; fixed (CI asserts it). The tool reads without taking a lock: registry and `.bak`, Docker app secrets, app environment file, secret files, speech client list and version file, backup index and backup files, `pg_hba.conf`, cluster marker, key ring files. Lock files are 0600, on native Linux in `/run`.
  - Linux, writes (**fixed**, Linux tests green in CI run 51196976023): no existing file another account can open is written into any more (`postgresql.conf`, the cluster marker, leftover partials of the second target and of the re-wrap are replaced). New files in folders others can list (`index.json`, speech client list, backup, re-wrap and second-target partials) are created 0600 and get their final mode before the rename; key files stay 0600.
  - Still true on Linux: an app's own .NET reader of `atrium.json` can be blocked by another app's lock (the client library's job); `File.Replace` makes `.bak` as a hard link and would fall back to a copy, which takes a lock, on a file system without hard links; a descriptor opened before a lock file's mode was narrowed stays open; a restore writes key ring files into a new folder with the default mode (only root and the app can reach the final folder).
  - **Windows share modes: open, not fixed.** An account with read access only can open a file and share nothing; share modes cannot be bypassed, also not by an administrator. Shown by `ShareModeWindowsTests` (same account, the operating system applies share modes per handle): while `atrium.json` is held every registry read and write fails (exit 1), a good `.bak` does not help; holding only `.bak` fails every write; an ordinary reader that shares read but not delete (the .NET default) already fails every write, also by accident; `index.json`, the speech client list and an app secret can be held in the same way. `atrium.json` and `.bak` are readable by all Users, so on a shared computer any local user can stop provisioning. A backup or app secret can be held by the accounts allowed to read it. Fixing it needs a design change (authoritative registry where only administrators can open it, a published copy for apps).
  - 6.2-6.3 **designed, not built**: the one-shot jobs `atrium-backup` (host timer) and `atrium-restore` (host path unit, no admin secret mounted), and a CI job that runs an app compose through them.
- **P8 PostgreSQL major upgrade**, **P9 Auditus move guide**: not started. Until P8 exists, a future PG major cannot be rolled out by Atrium.
- **P7 CogiArt.Common client**: owner decides on the push; nothing in Atrium depends on it, but no app can consume Atrium without it.

## Exit codes (tool)

0 ok, 1 error, 2 usage, 3 lock timeout, 4 apps still registered, 5 newer Atrium kept, 6 old Auditus structure, 7 port problem, 8 PostgreSQL or speech service unhealthy, 9 recovery key mismatch, 10 restore verification failed, 11 registered but models not installed, 12 status only: healthy but no recovery key yet, **13 installed Atrium older than the app's `--atrium-min-version`**.

## Known gaps in what exists

- Linux `models add` installs through the speech service API; it is only tested with a fake, never with a real download.
- Linux `status` reports the speech service by its health endpoint only; there is no check of the model files' hashes.
- The registry file is 0644 on purpose (apps read it; it holds no secret, only hashes and ports).
- Restore on Linux runs as the unprivileged peer role `atrium_restore`; restoring a backup from the app's own `app-made` folder needs `--confirm-app-made`.
- CI runs on `ubuntu-latest` and `windows-latest` only; no Debian, no older Ubuntu.

## Proposed order

Owner manual tests (`docs/owner-manual-tests.md`) → arm64 Linux run proof → owner-gated items → signing → tag (owner). Docker, P8 and P9 can follow v0.1.0.
